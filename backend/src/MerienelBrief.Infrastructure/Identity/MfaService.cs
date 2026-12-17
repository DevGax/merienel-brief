using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MerienelBrief.Application.Common;
using MerienelBrief.Domain.Audit;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace MerienelBrief.Infrastructure.Identity;

public sealed record MfaStatus(bool Enabled, bool Required, int RecoveryCodesLeft);

public sealed record MfaSetup(string SharedKey, string AuthenticatorUri);

public enum MfaOutcome
{
    Done,
    InvalidCode,
    WrongPassword,
    AlreadyEnabled,
    NotEnabled,
}

public sealed record MfaResult(MfaOutcome Outcome, IReadOnlyList<string>? RecoveryCodes = null);

/// <summary>
/// Segundo factor con TOTP (RFC 6238, apps de autenticación) y códigos de recuperación de un solo uso
/// (M10, hallazgo A1 de SECURITY_REVIEW.md, ADR-035). Obligatorio para Editor y Admin; opcional para lectores.
/// El secreto y los códigos se guardan cifrados (<see cref="ProtectedUserStore"/>).
/// </summary>
public sealed partial class MfaService(
    UserManager<AppUser> users,
    AppDbContext db,
    RefreshTokenService refreshTokens,
    Auditor auditor,
    TimeProvider clock,
    ILogger<MfaService> logger)
{
    public const int RecoveryCodeCount = 10;
    public const string Issuer = "MERIENEL BRIEF";

    /// <summary>Un mismo código TOTP no se acepta dos veces mientras pueda seguir siendo válido (ASVS 2.8.4).</summary>
    private const int ReplayWindowSteps = 5;

    private const string ReplayProvider = "[Merienel]";
    private const string ReplayTokenName = "LastTotp";

    public static bool IsRequiredFor(IEnumerable<string> roles) =>
        roles.Any(r => r is SystemRoles.Editor or SystemRoles.Admin);

    public async Task<MfaStatus> StatusAsync(Guid userId)
    {
        var user = await RequireAsync(userId);
        return new MfaStatus(
            user.TwoFactorEnabled,
            IsRequiredFor(await users.GetRolesAsync(user)),
            user.TwoFactorEnabled ? await users.CountRecoveryCodesAsync(user) : 0);
    }

    /// <summary>Genera un secreto nuevo (aún sin activar). Repetirlo sustituye el anterior.</summary>
    public async Task<(MfaOutcome Outcome, MfaSetup? Setup)> SetupAsync(Guid userId)
    {
        var user = await RequireAsync(userId);
        if (user.TwoFactorEnabled)
        {
            return (MfaOutcome.AlreadyEnabled, null);
        }

        Check(await users.ResetAuthenticatorKeyAsync(user));
        var key = (await users.GetAuthenticatorKeyAsync(user))!;
        var label = Uri.EscapeDataString(Issuer) + ":" + Uri.EscapeDataString(user.Email!);
        var uri = $"otpauth://totp/{label}?secret={key}&issuer={Uri.EscapeDataString(Issuer)}&digits=6&period=30";
        return (MfaOutcome.Done, new MfaSetup(FormatKey(key), uri));
    }

    /// <summary>
    /// Activa el segundo factor si el código del secreto pendiente es correcto. Devuelve los códigos de recuperación
    /// (solo se muestran ahora) y marca como verificada la sesión actual, si se conoce.
    /// </summary>
    public async Task<MfaResult> EnableAsync(Guid userId, string code, Guid? currentSession, AuditActor actor, CancellationToken cancellationToken)
    {
        var user = await RequireAsync(userId);
        if (user.TwoFactorEnabled)
        {
            return new MfaResult(MfaOutcome.AlreadyEnabled);
        }

        if (Normalize(code) is not { } totp || !TotpPattern().IsMatch(totp) || !await VerifyTotpAsync(user, totp))
        {
            return new MfaResult(MfaOutcome.InvalidCode);
        }

        Check(await users.SetTwoFactorEnabledAsync(user, true));
        var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount))!.ToList();
        if (currentSession is { } family)
        {
            await refreshTokens.MarkMfaVerifiedAsync(family, cancellationToken);
        }

        await AuditAsync(actor, "account.mfa-enabled", user.Id, cancellationToken);
        LogEnabled(logger, user.Id);
        return new MfaResult(MfaOutcome.Done, codes);
    }

    /// <summary>Desactiva el segundo factor (contraseña y código). Las sesiones dejan de contar como verificadas.</summary>
    public async Task<MfaResult> DisableAsync(Guid userId, string password, string code, AuditActor actor, CancellationToken cancellationToken)
    {
        var user = await RequireAsync(userId);
        if (!user.TwoFactorEnabled)
        {
            return new MfaResult(MfaOutcome.NotEnabled);
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            return new MfaResult(MfaOutcome.WrongPassword);
        }

        if (!await VerifyCodeAsync(user, code))
        {
            return new MfaResult(MfaOutcome.InvalidCode);
        }

        await TurnOffAsync(user, cancellationToken);
        await AuditAsync(actor, "account.mfa-disabled", user.Id, cancellationToken);
        LogDisabled(logger, user.Id);
        return new MfaResult(MfaOutcome.Done);
    }

    public async Task<MfaResult> RegenerateRecoveryCodesAsync(Guid userId, string code, AuditActor actor, CancellationToken cancellationToken)
    {
        var user = await RequireAsync(userId);
        if (!user.TwoFactorEnabled)
        {
            return new MfaResult(MfaOutcome.NotEnabled);
        }

        if (Normalize(code) is not { } totp || !TotpPattern().IsMatch(totp) || !await VerifyTotpAsync(user, totp))
        {
            return new MfaResult(MfaOutcome.InvalidCode);
        }

        var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount))!.ToList();
        await AuditAsync(actor, "account.mfa-recovery-codes", user.Id, cancellationToken);
        return new MfaResult(MfaOutcome.Done, codes);
    }

    /// <summary>
    /// Comprueba un código de acceso: TOTP de 6 dígitos (sin repetir uno ya usado) o código de recuperación, que se
    /// consume. No cuenta intentos fallidos: eso lo hace quien llama.
    /// </summary>
    public async Task<bool> VerifyCodeAsync(AppUser user, string code)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (Normalize(code) is not { } normalized)
        {
            return false;
        }

        if (TotpPattern().IsMatch(normalized))
        {
            return await VerifyTotpAsync(user, normalized);
        }

        var redeemed = await users.RedeemTwoFactorRecoveryCodeAsync(user, normalized.ToUpperInvariant());
        if (redeemed.Succeeded)
        {
            LogRecoveryCodeUsed(logger, user.Id);
        }

        return redeemed.Succeeded;
    }

    /// <summary>Quita el segundo factor sin código (lo usa un Admin cuando alguien pierde el dispositivo).</summary>
    internal async Task TurnOffAsync(AppUser user, CancellationToken cancellationToken)
    {
        Check(await users.SetTwoFactorEnabledAsync(user, false));
        Check(await users.RemoveAuthenticationTokenAsync(user, ProtectedUserStore.InternalProvider, ProtectedUserStore.AuthenticatorKeyTokenName));
        Check(await users.RemoveAuthenticationTokenAsync(user, ProtectedUserStore.InternalProvider, ProtectedUserStore.RecoveryCodesTokenName));
        Check(await users.UpdateSecurityStampAsync(user));
        Check(await users.RemoveAuthenticationTokenAsync(user, ReplayProvider, ReplayTokenName));
        await refreshTokens.ClearMfaAsync(user.Id, cancellationToken);
    }

    private async Task<bool> VerifyTotpAsync(AppUser user, string code)
    {
        if (!await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, code))
        {
            return false;
        }

        // Antirrepetición: los códigos aceptados mientras aún pueden ser válidos (hash y paso de 30 s en que se usaron).
        var step = clock.GetUtcNow().ToUnixTimeSeconds() / 30;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(user.Id.ToString("N") + ":" + code)));
        var stored = await users.GetAuthenticationTokenAsync(user, ReplayProvider, ReplayTokenName) ?? string.Empty;
        var recent = stored.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => entry.Split(':'))
            .Where(parts => parts.Length == 2
                && long.TryParse(parts[0], CultureInfo.InvariantCulture, out var used)
                && Math.Abs(step - used) <= ReplayWindowSteps)
            .Select(parts => (Step: parts[0], Hash: parts[1]))
            .ToList();
        if (recent.Any(r => r.Hash == hash))
        {
            LogReplay(logger, user.Id);
            return false;
        }

        recent.Add((step.ToString(CultureInfo.InvariantCulture), hash));
        Check(await users.SetAuthenticationTokenAsync(user, ReplayProvider, ReplayTokenName, string.Join(';', recent.Select(r => $"{r.Step}:{r.Hash}"))));
        return true;
    }

    private async Task AuditAsync(AuditActor actor, string action, Guid userId, CancellationToken cancellationToken)
    {
        auditor.Record(actor, action, "user", userId.ToString());
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<AppUser> RequireAsync(Guid userId) =>
        await users.FindByIdAsync(userId.ToString()) ?? throw new KeyNotFoundException($"Usuario {userId} no encontrado.");

    private static string? Normalize(string? code)
    {
        var compact = code?.Replace(" ", string.Empty, StringComparison.Ordinal).Trim();
        return string.IsNullOrEmpty(compact) || compact.Length > 32 ? null : compact;
    }

    /// <summary>Clave en grupos de cuatro, para escribirla a mano en la app.</summary>
    private static string FormatKey(string key)
    {
        var groups = Enumerable.Range(0, (key.Length + 3) / 4).Select(i => key.Substring(i * 4, Math.Min(4, key.Length - (i * 4))));
        return string.Join(' ', groups).ToLowerInvariant();
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Identity: " + string.Join(", ", result.Errors.Select(e => e.Code)));
        }
    }

    [GeneratedRegex("^[0-9]{6}$")]
    private static partial Regex TotpPattern();

    [LoggerMessage(Level = LogLevel.Information, Message = "Segundo factor activado para {UserId}")]
    private static partial void LogEnabled(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Segundo factor desactivado para {UserId}")]
    private static partial void LogDisabled(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Código de recuperación usado por {UserId}")]
    private static partial void LogRecoveryCodeUsed(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Código TOTP repetido rechazado para {UserId}")]
    private static partial void LogReplay(ILogger logger, Guid userId);
}
