namespace MerienelBrief.Infrastructure.Identity;

/// <summary>
/// Token de refresco rotatorio (docs/SECURITY.md §1). Solo se guarda el hash SHA-256 del valor;
/// todos los tokens de una misma sesión comparten <see cref="FamilyId"/> para detectar reutilización.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public Guid UserId { get; init; }

    public required string TokenHash { get; init; }

    public Guid FamilyId { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset ExpiresAt { get; init; }

    public DateTimeOffset? RevokedAt { get; set; }

    public Guid? ReplacedById { get; set; }

    public string? CreatedIp { get; init; }

    public string? UserAgent { get; init; }

    /// <summary>
    /// Momento en que la sesión superó el segundo factor (M10, ADR-035). Se hereda en cada rotación: el access token
    /// de una sesión así lleva <c>amr=mfa</c>, que exigen las políticas de Editor y Admin.
    /// </summary>
    public DateTimeOffset? MfaVerifiedAt { get; set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;
}
