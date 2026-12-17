using System.Security.Cryptography;
using System.Text;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Infrastructure.Identity;

public sealed record ClientInfo(string? Ip, string? UserAgent);

public sealed record IssuedRefreshToken(string Value, DateTimeOffset ExpiresAt, Guid FamilyId);

public enum RefreshOutcome
{
    Rotated,
    Invalid,
    Reused,
}

public sealed record RefreshResult(RefreshOutcome Outcome, Guid UserId = default, IssuedRefreshToken? Token = null);

/// <summary>
/// Tokens de refresco rotatorios con detección de reutilización (docs/SECURITY.md §1): cada uso revoca el
/// token y emite otro de la misma familia; presentar un token ya rotado revoca la familia entera.
/// </summary>
public sealed partial class RefreshTokenService(
    AppDbContext db,
    IOptions<AuthOptions> options,
    TimeProvider clock,
    ILogger<RefreshTokenService> logger)
{
    private const int TokenBytes = 32;

    /// <summary>Ventana en la que un token recién rotado no se considera reutilizado (carrera entre pestañas).</summary>
    public static readonly TimeSpan ReuseGracePeriod = TimeSpan.FromSeconds(30);

    public async Task<IssuedRefreshToken> IssueAsync(Guid userId, ClientInfo client, CancellationToken cancellationToken) =>
        await CreateAsync(userId, Guid.CreateVersion7(), client, cancellationToken);

    public async Task<RefreshResult> RotateAsync(string presented, ClientInfo client, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var hash = Hash(presented);
        var current = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);

        if (current is null || now >= current.ExpiresAt)
        {
            return new RefreshResult(RefreshOutcome.Invalid);
        }

        if (current.RevokedAt is { } revokedAt)
        {
            // Dos pestañas que refrescan a la vez presentan el mismo token: si acaba de rotarse,
            // no es un robo sino una carrera legítima (ADR-021).
            if (current.ReplacedById is not null && now - revokedAt < ReuseGracePeriod)
            {
                return new RefreshResult(RefreshOutcome.Invalid);
            }

            // Un token ya usado vuelve a presentarse: posible robo. Se corta toda la sesión.
            await RevokeFamilyAsync(current.FamilyId, cancellationToken);
            LogReuse(logger, current.UserId, current.FamilyId);
            return new RefreshResult(RefreshOutcome.Reused, current.UserId);
        }

        // La rotación hereda la caducidad de la sesión: dura RefreshTokenDays desde el login, no desde el último
        // uso, y obliga a volver a autenticarse aunque la sesión se use a diario (ASVS 3.3.2, docs/SECURITY_REVIEW.md).
        var next = NewToken(current.UserId, current.FamilyId, client, now, out var value, current.ExpiresAt);

        // Reclamo atómico: solo una petición concurrente puede rotar este token.
        var claimed = await db.RefreshTokens
            .Where(t => t.Id == current.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.ReplacedById, next.Id),
                cancellationToken);
        if (claimed == 0)
        {
            return new RefreshResult(RefreshOutcome.Invalid);
        }

        db.RefreshTokens.Add(next);
        await db.SaveChangesAsync(cancellationToken);

        return new RefreshResult(RefreshOutcome.Rotated, current.UserId, new IssuedRefreshToken(value, next.ExpiresAt, next.FamilyId));
    }

    /// <summary>Revoca la sesión a la que pertenece el token presentado (cierre de sesión).</summary>
    public async Task RevokeSessionAsync(string presented, CancellationToken cancellationToken)
    {
        var hash = Hash(presented);
        var family = await db.RefreshTokens.Where(t => t.TokenHash == hash).Select(t => (Guid?)t.FamilyId).SingleOrDefaultAsync(cancellationToken);
        if (family is { } id)
        {
            await RevokeFamilyAsync(id, cancellationToken);
        }
    }

    /// <summary>Revoca todas las sesiones del usuario, salvo opcionalmente una familia (la sesión actual).</summary>
    public async Task<int> RevokeAllAsync(Guid userId, Guid? exceptFamily, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null && (exceptFamily == null || t.FamilyId != exceptFamily))
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }

    public async Task<Guid?> FindFamilyAsync(string presented, CancellationToken cancellationToken)
    {
        var hash = Hash(presented);
        return await db.RefreshTokens.Where(t => t.TokenHash == hash).Select(t => (Guid?)t.FamilyId).SingleOrDefaultAsync(cancellationToken);
    }

    private async Task RevokeFamilyAsync(Guid familyId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }

    private async Task<IssuedRefreshToken> CreateAsync(Guid userId, Guid familyId, ClientInfo client, CancellationToken cancellationToken)
    {
        var token = NewToken(userId, familyId, client, clock.GetUtcNow(), out var value);
        db.RefreshTokens.Add(token);
        await db.SaveChangesAsync(cancellationToken);
        return new IssuedRefreshToken(value, token.ExpiresAt, familyId);
    }

    private RefreshToken NewToken(Guid userId, Guid familyId, ClientInfo client, DateTimeOffset now, out string value, DateTimeOffset? sessionExpiresAt = null)
    {
        value = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(TokenBytes));
        return new RefreshToken
        {
            UserId = userId,
            FamilyId = familyId,
            TokenHash = Hash(value),
            CreatedAt = now,
            ExpiresAt = sessionExpiresAt ?? now.AddDays(options.Value.RefreshTokenDays),
            CreatedIp = client.Ip,
            UserAgent = client.UserAgent is { Length: > 256 } ua ? ua[..256] : client.UserAgent,
        };
    }

    internal static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reutilización de refresh token: revocada la sesión {FamilyId} del usuario {UserId}")]
    private static partial void LogReuse(ILogger logger, Guid userId, Guid familyId);
}
