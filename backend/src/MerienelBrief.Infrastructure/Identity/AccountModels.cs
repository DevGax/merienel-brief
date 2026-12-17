using MerienelBrief.Domain.Accounts;

namespace MerienelBrief.Infrastructure.Identity;

public sealed record RegisterCommand(string Email, string Password, string? DisplayName, string TimeZone);

/// <param name="MfaEnabled">La cuenta tiene activado el segundo factor.</param>
public sealed record UserSummary(Guid Id, string Email, string? DisplayName, IReadOnlyList<string> Roles, bool MfaEnabled = false);

/// <summary>Sesión emitida. <see cref="IssuedRefreshToken.Mfa"/> dice si superó el segundo factor.</summary>
public sealed record SessionTokens(AccessToken Access, IssuedRefreshToken Refresh, UserSummary User);

/// <summary>Reto firmado y de vida corta que sustituye a la sesión cuando la cuenta tiene segundo factor.</summary>
public sealed record MfaChallenge(string Value, DateTimeOffset ExpiresAt);

public enum LoginOutcome
{
    Success,
    InvalidCredentials,
    EmailNotVerified,

    /// <summary>Contraseña correcta; falta el segundo factor (<see cref="LoginResult.Challenge"/>).</summary>
    MfaRequired,
}

public sealed record LoginResult(LoginOutcome Outcome, SessionTokens? Session = null, MfaChallenge? Challenge = null);

/// <summary>Resultado de una operación con errores de validación por campo (se devuelven como 400).</summary>
public sealed record AccountResult(IReadOnlyDictionary<string, string[]> Errors)
{
    public static readonly AccountResult Ok = new(new Dictionary<string, string[]>());

    public bool Succeeded => Errors.Count == 0;

    public static AccountResult Failed(string field, params string[] messages) =>
        new(new Dictionary<string, string[]> { [field] = messages });
}

public sealed record ProfileDto(
    Guid Id,
    string Email,
    string? DisplayName,
    string TimeZone,
    string? PendingTimeZone,
    DateTimeOffset? PendingTimeZoneEffectiveAt,
    DateTimeOffset? TimeZoneChangeAvailableAt,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt);

public sealed record UpdateProfileCommand(string? DisplayName, string? TimeZone);

public sealed record PreferencesDto(ThemePreference Theme, int FontScalePercent, bool ReducedMotion, IReadOnlyList<Guid> PreferredCategoryIds);

public sealed record SessionExportDto(DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? RevokedAt, string? Ip, string? UserAgent);

public sealed record AccountExportDto(
    DateTimeOffset ExportedAt,
    ProfileDto Profile,
    PreferencesDto Preferences,
    IReadOnlyList<SessionExportDto> Sessions,
    Application.Library.ReadingDataExportDto Reading);
