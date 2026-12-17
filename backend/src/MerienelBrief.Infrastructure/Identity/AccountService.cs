using System.Text;
using MerienelBrief.Domain.Accounts;
using MerienelBrief.Domain.Audit;
using MerienelBrief.Domain.Common;
using MerienelBrief.Infrastructure.Email;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Infrastructure.Identity;

/// <summary>
/// Casos de uso de cuenta sobre ASP.NET Core Identity (ADR-021). Las respuestas de registro,
/// reenvío y olvido de contraseña son idénticas exista o no la cuenta (no enumeración).
/// </summary>
public sealed partial class AccountService(
    UserManager<AppUser> users,
    AppDbContext db,
    RefreshTokenService refreshTokens,
    AccessTokenIssuer accessTokens,
    EmailOutbox outbox,
    IOptions<AuthOptions> options,
    TimeProvider clock,
    Application.Library.LibraryService library,
    MfaService mfa,
    IDataProtectionProvider protection,
    ILogger<AccountService> logger)
{
    public const int DisplayNameMaxLength = 80;

    // Hash de referencia para igualar el tiempo de respuesta cuando el correo no existe.
    private static readonly Lazy<string> DummyHash = new(() =>
        new PasswordHasher<AppUser>().HashPassword(new AppUser(), Guid.NewGuid().ToString()));

    public async Task<AccountResult> RegisterAsync(RegisterCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var email = command.Email.Trim();

        // Primero la política de contraseña, igual para cuentas nuevas y existentes (no enumeración).
        var candidate = new AppUser { Email = email, UserName = email };
        var passwordCheck = await ValidatePasswordAsync(candidate, command.Password);
        if (!passwordCheck.Succeeded)
        {
            return passwordCheck;
        }

        var schedule = TimeZoneSchedule.Initial(command.TimeZone);

        var existing = await users.FindByEmailAsync(email);
        if (existing is not null)
        {
            if (existing.EmailConfirmed)
            {
                outbox.Enqueue(AccountEmails.AccountAlreadyExists(email, Link("/entrar"), Link("/recuperar-contrasena")));
            }
            else
            {
                await SendVerificationAsync(existing);
            }

            return AccountResult.Ok;
        }

        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            Email = email,
            UserName = email,
            DisplayName = NormalizeDisplayName(command.DisplayName),
            CreatedAt = clock.GetUtcNow(),
            TimeZoneSchedule = schedule,
        };

        var created = await users.CreateAsync(user, command.Password);
        if (!created.Succeeded)
        {
            // Carrera con otro registro del mismo correo: se responde igual que si ya existiera.
            if (created.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateUserName) or nameof(IdentityErrorDescriber.DuplicateEmail)))
            {
                return AccountResult.Ok;
            }

            return ToResult(created, "email");
        }

        await users.AddToRoleAsync(user, SystemRoles.Reader);
        db.UserPreferences.Add(UserPreferences.CreateDefault(user.Id));
        await db.SaveChangesAsync(cancellationToken);

        await SendVerificationAsync(user);
        LogRegistered(logger, user.Id);
        return AccountResult.Ok;
    }

    public async Task<bool> VerifyEmailAsync(Guid userId, string encodedToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || Decode(encodedToken) is not { } token)
        {
            return false;
        }

        if (user.EmailConfirmed)
        {
            return true;
        }

        return (await users.ConfirmEmailAsync(user, token)).Succeeded;
    }

    public async Task ResendVerificationAsync(string email)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is { EmailConfirmed: false })
        {
            await SendVerificationAsync(user);
        }
    }

    public async Task<LoginResult> LoginAsync(string email, string password, ClientInfo client, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            new PasswordHasher<AppUser>().VerifyHashedPassword(new AppUser(), DummyHash.Value, password);
            return new LoginResult(LoginOutcome.InvalidCredentials);
        }

        // Un bloqueo (por intentos o de un Admin) se responde igual que una contraseña incorrecta para no revelar que la cuenta existe.
        if (user.BlockedAt is not null || await users.IsLockedOutAsync(user))
        {
            LogLockedOutAttempt(logger, user.Id);
            return new LoginResult(LoginOutcome.InvalidCredentials);
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            if (await users.IsLockedOutAsync(user))
            {
                LogLockedOut(logger, user.Id);
            }

            return new LoginResult(LoginOutcome.InvalidCredentials);
        }

        if (!user.EmailConfirmed)
        {
            return new LoginResult(LoginOutcome.EmailNotVerified);
        }

        // Con segundo factor, la contraseña solo da un reto. Los intentos fallidos no se ponen a cero hasta superar
        // también el código: si no, acertar la contraseña permitiría probar códigos sin límite.
        if (user.TwoFactorEnabled)
        {
            return new LoginResult(LoginOutcome.MfaRequired, Challenge: CreateChallenge(user));
        }

        return new LoginResult(LoginOutcome.Success, await CompleteLoginAsync(user, client, mfa: false, cancellationToken));
    }

    /// <summary>Segundo paso del acceso: reto de <see cref="LoginAsync"/> y código TOTP o de recuperación.</summary>
    public async Task<LoginResult> CompleteMfaLoginAsync(string challenge, string code, ClientInfo client, CancellationToken cancellationToken)
    {
        if (ReadChallenge(challenge) is not { } parsed
            || await users.FindByIdAsync(parsed.UserId.ToString()) is not { } user
            || user.SecurityStamp != parsed.Stamp
            || !user.TwoFactorEnabled
            || user.BlockedAt is not null
            || await users.IsLockedOutAsync(user))
        {
            return new LoginResult(LoginOutcome.InvalidCredentials);
        }

        if (!await mfa.VerifyCodeAsync(user, code))
        {
            await users.AccessFailedAsync(user);
            if (await users.IsLockedOutAsync(user))
            {
                LogLockedOut(logger, user.Id);
            }

            return new LoginResult(LoginOutcome.InvalidCredentials);
        }

        return new LoginResult(LoginOutcome.Success, await CompleteLoginAsync(user, client, mfa: true, cancellationToken));
    }

    private async Task<SessionTokens> CompleteLoginAsync(AppUser user, ClientInfo client, bool mfa, CancellationToken cancellationToken)
    {
        await users.ResetAccessFailedCountAsync(user);
        user.LastLoginAt = clock.GetUtcNow();
        await users.UpdateAsync(user);

        var refresh = await refreshTokens.IssueAsync(user.Id, client, cancellationToken, mfa);
        return await CreateSessionAsync(user, refresh);
    }

    /// <summary>Reto firmado con Data Protection, válido 5 minutos y ligado al sello de seguridad de la cuenta.</summary>
    private MfaChallenge CreateChallenge(AppUser user)
    {
        var lifetime = TimeSpan.FromMinutes(5);
        var value = ChallengeProtector.Protect($"{user.Id:N}|{user.SecurityStamp}", lifetime);
        return new MfaChallenge(value, clock.GetUtcNow().Add(lifetime));
    }

    private (Guid UserId, string Stamp)? ReadChallenge(string challenge)
    {
        try
        {
            var payload = ChallengeProtector.Unprotect(challenge);
            return payload.Split('|') is [var id, var stamp] && Guid.TryParseExact(id, "N", out var userId) ? (userId, stamp) : null;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    private ITimeLimitedDataProtector ChallengeProtector =>
        protection.CreateProtector("MerienelBrief.Mfa.LoginChallenge.v1").ToTimeLimitedDataProtector();

    public async Task<(RefreshOutcome Outcome, SessionTokens? Session)> RefreshAsync(string presented, ClientInfo client, CancellationToken cancellationToken)
    {
        var result = await refreshTokens.RotateAsync(presented, client, cancellationToken);
        if (result.Outcome != RefreshOutcome.Rotated || result.Token is null)
        {
            return (result.Outcome, null);
        }

        var user = await users.FindByIdAsync(result.UserId.ToString());
        if (user is null || user.BlockedAt is not null || await users.IsLockedOutAsync(user))
        {
            await refreshTokens.RevokeAllAsync(result.UserId, null, cancellationToken);
            return (RefreshOutcome.Invalid, null);
        }

        return (RefreshOutcome.Rotated, await CreateSessionAsync(user, result.Token));
    }

    public Task LogoutAsync(string presented, CancellationToken cancellationToken) =>
        refreshTokens.RevokeSessionAsync(presented, cancellationToken);

    public async Task ForgotPasswordAsync(string email)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            return;
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        outbox.Enqueue(AccountEmails.ResetPassword(user.Email!, user.DisplayName, Link("/restablecer-contrasena", user.Id, token)));
    }

    public async Task<AccountResult> ResetPasswordAsync(Guid userId, string encodedToken, string newPassword, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || Decode(encodedToken) is not { } token)
        {
            return InvalidLink();
        }

        var passwordCheck = await ValidatePasswordAsync(user, newPassword);
        if (!passwordCheck.Succeeded)
        {
            return passwordCheck;
        }

        var reset = await users.ResetPasswordAsync(user, token, newPassword);
        if (!reset.Succeeded)
        {
            return reset.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken)) ? InvalidLink() : ToResult(reset, "newPassword");
        }

        // Quien restablece desde el enlace demuestra que controla el correo.
        user.EmailConfirmed = true;
        await users.UpdateAsync(user);
        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        var revoked = await refreshTokens.RevokeAllAsync(user.Id, null, cancellationToken);
        outbox.Enqueue(AccountEmails.PasswordChanged(user.Email!, user.DisplayName));
        LogPasswordReset(logger, user.Id, revoked);
        return AccountResult.Ok;
    }

    public async Task<AccountResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, Guid? currentSession, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(userId);
        var passwordCheck = await ValidatePasswordAsync(user, newPassword);
        if (!passwordCheck.Succeeded)
        {
            return passwordCheck;
        }

        var changed = await users.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!changed.Succeeded)
        {
            return changed.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch))
                ? AccountResult.Failed("currentPassword", "La contraseña actual no es correcta.")
                : ToResult(changed, "newPassword");
        }

        await refreshTokens.RevokeAllAsync(user.Id, currentSession, cancellationToken);
        outbox.Enqueue(AccountEmails.PasswordChanged(user.Email!, user.DisplayName));
        return AccountResult.Ok;
    }

    public async Task<ProfileDto> GetProfileAsync(Guid userId)
    {
        var user = await RequireUserAsync(userId);
        return await ToProfileAsync(user);
    }

    public async Task<ProfileDto> UpdateProfileAsync(Guid userId, UpdateProfileCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var user = await RequireUserAsync(userId);
        var now = clock.GetUtcNow();

        if (command.DisplayName is not null)
        {
            user.DisplayName = NormalizeDisplayName(command.DisplayName);
        }

        if (command.TimeZone is not null)
        {
            user.TimeZoneSchedule = user.TimeZoneSchedule.RequestChange(command.TimeZone, now);
        }
        else
        {
            user.TimeZoneSchedule = user.TimeZoneSchedule.Settle(now);
        }

        var updated = await users.UpdateAsync(user);
        if (!updated.Succeeded)
        {
            throw new DomainException("profile-update-failed", string.Join(" ", updated.Errors.Select(e => e.Description)));
        }

        return await ToProfileAsync(user);
    }

    public async Task<PreferencesDto> GetPreferencesAsync(Guid userId, CancellationToken cancellationToken) =>
        ToDto(await RequirePreferencesAsync(userId, cancellationToken));

    public async Task<PreferencesDto> UpdatePreferencesAsync(Guid userId, PreferencesDto request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var requested = request.PreferredCategoryIds.Distinct().ToList();
        var known = await db.Categories
            .Where(c => requested.Contains(c.Id) && c.IsEnabled && c.DeletedAt == null)
            .Select(c => c.Id)
            .ToListAsync(cancellationToken);
        if (known.Count != requested.Count)
        {
            throw new DomainException("unknown-category", "Alguna de las categorías elegidas no existe o no está disponible.");
        }

        var prefs = await RequirePreferencesAsync(userId, cancellationToken);
        prefs.Update(request.Theme, request.FontScalePercent, request.ReducedMotion, requested);
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(prefs);
    }

    public async Task<AccountExportDto> ExportAsync(Guid userId, CancellationToken cancellationToken)
    {
        var profile = await GetProfileAsync(userId);
        var preferences = await GetPreferencesAsync(userId, cancellationToken);
        var sessions = await db.RefreshTokens
            .Where(t => t.UserId == userId)
            .OrderBy(t => t.CreatedAt)
            .Select(t => new SessionExportDto(t.CreatedAt, t.ExpiresAt, t.RevokedAt, t.CreatedIp, t.UserAgent))
            .ToListAsync(cancellationToken);
        var reading = await library.ExportAsync(userId, cancellationToken);
        return new AccountExportDto(clock.GetUtcNow(), profile, preferences, sessions, reading);
    }

    /// <summary>
    /// Borrado físico de la cuenta y sus datos en cascada (RGPD, docs/DATABASE.md). En la misma transacción se
    /// anonimiza la auditoría: el actor y la IP de sus acciones, y el objeto y los datos de las acciones sobre su
    /// cuenta (ADR-034). Queda un registro <c>account.deleted</c> sin datos personales.
    /// </summary>
    public async Task<bool> DeleteAccountAsync(Guid userId, string password)
    {
        var user = await RequireUserAsync(userId);
        if (!await users.CheckPasswordAsync(user, password))
        {
            return false;
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        var anonymized = await db.Database
            .SqlQuery<int>($"SELECT app.anonymize_audit_subject({userId}) AS \"Value\"")
            .SingleAsync();

        var deleted = await users.DeleteAsync(user);
        if (!deleted.Succeeded)
        {
            throw new InvalidOperationException("No se pudo borrar la cuenta: " + string.Join(", ", deleted.Errors.Select(e => e.Code)));
        }

        db.AuditLogs.Add(AuditLog.Record(
            AuditActor.System, "account.deleted", "user", AnonymizedSubject, before: null,
            after: $$"""{"auditRowsAnonymized":{{anonymized}}}""", clock.GetUtcNow()));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        LogDeleted(logger, userId);
        return true;
    }

    /// <summary>Valor de <c>entity_id</c> de los registros sobre una cuenta borrada (lo fija la función SQL).</summary>
    public const string AnonymizedSubject = "anonimizado";

    private async Task<SessionTokens> CreateSessionAsync(AppUser user, IssuedRefreshToken refresh)
    {
        var roles = (await users.GetRolesAsync(user)).Order(StringComparer.Ordinal).ToList();
        return new SessionTokens(accessTokens.Issue(user.Id, roles, refresh.Mfa), refresh, new UserSummary(user.Id, user.Email!, user.DisplayName, roles, user.TwoFactorEnabled));
    }

    private async Task<ProfileDto> ToProfileAsync(AppUser user)
    {
        var now = clock.GetUtcNow();
        var schedule = user.TimeZoneSchedule.Settle(now);
        var roles = (await users.GetRolesAsync(user)).Order(StringComparer.Ordinal).ToList();
        DateTimeOffset? nextChange = schedule.LastChangedAt is { } last && now - last < TimeZoneSchedule.MinimumInterval
            ? last + TimeZoneSchedule.MinimumInterval
            : null;
        return new ProfileDto(
            user.Id,
            user.Email!,
            user.DisplayName,
            schedule.Current,
            schedule.Pending,
            schedule.PendingEffectiveAt,
            nextChange,
            roles,
            user.CreatedAt);
    }

    private async Task<UserPreferences> RequirePreferencesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var prefs = await db.UserPreferences.Include(p => p.PreferredCategories).SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken);
        if (prefs is null)
        {
            prefs = UserPreferences.CreateDefault(userId);
            db.UserPreferences.Add(prefs);
        }

        return prefs;
    }

    private static PreferencesDto ToDto(UserPreferences prefs) =>
        new(prefs.Theme, prefs.FontScalePercent, prefs.ReducedMotion, [.. prefs.PreferredCategories.Select(c => c.CategoryId).Order()]);

    private async Task<AppUser> RequireUserAsync(Guid userId) =>
        await users.FindByIdAsync(userId.ToString())
        ?? throw new DomainException("user-not-found", "La cuenta ya no existe.");

    private async Task<AccountResult> ValidatePasswordAsync(AppUser user, string password)
    {
        var errors = new List<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, user, password);
            errors.AddRange(result.Errors.Select(e => e.Description));
        }

        return errors.Count == 0 ? AccountResult.Ok : AccountResult.Failed("password", [.. errors.Distinct()]);
    }

    private async Task SendVerificationAsync(AppUser user)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        outbox.Enqueue(AccountEmails.VerifyEmail(user.Email!, user.DisplayName, Link("/verificar-email", user.Id, token)));
    }

    private Uri Link(string path, Guid userId, string token) =>
        Link($"{path}?u={userId}&t={WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token))}");

    private Uri Link(string pathAndQuery) => new(options.Value.PublicBaseUrl.TrimEnd('/') + pathAndQuery);

    private static string? Decode(string encodedToken)
    {
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encodedToken));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string? NormalizeDisplayName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length > DisplayNameMaxLength
            ? throw new DomainException("invalid-display-name", $"El nombre no puede superar los {DisplayNameMaxLength} caracteres.")
            : trimmed;
    }

    private static AccountResult InvalidLink() =>
        AccountResult.Failed("token", "El enlace no es válido o ha caducado. Solicita uno nuevo.");

    private static AccountResult ToResult(IdentityResult result, string field) =>
        AccountResult.Failed(field, [.. result.Errors.Select(e => e.Description)]);

    [LoggerMessage(Level = LogLevel.Information, Message = "Cuenta creada {UserId}")]
    private static partial void LogRegistered(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cuenta {UserId} bloqueada temporalmente por intentos fallidos")]
    private static partial void LogLockedOut(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Intento de acceso a la cuenta bloqueada {UserId}")]
    private static partial void LogLockedOutAttempt(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Contraseña restablecida para {UserId}; {Revoked} tokens revocados")]
    private static partial void LogPasswordReset(ILogger logger, Guid userId, int revoked);

    [LoggerMessage(Level = LogLevel.Information, Message = "Cuenta {UserId} borrada por su titular")]
    private static partial void LogDeleted(ILogger logger, Guid userId);
}
