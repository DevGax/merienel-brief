using MerienelBrief.Application.Common;
using MerienelBrief.Domain.Audit;
using MerienelBrief.Domain.Common;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Infrastructure.Identity;

public sealed record AdminUserDto(
    Guid Id,
    string Email,
    string? DisplayName,
    string Role,
    bool EmailConfirmed,
    bool Blocked,
    string? BlockedReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt,
    bool MfaEnabled = false);

public sealed record AdminUserPage(IReadOnlyList<AdminUserDto> Items, string? NextCursor);

/// <summary>
/// Usuarios desde la administración: rol (Reader, Editor o Admin) y bloqueo. Nadie cambia su propio rol ni
/// se bloquea a sí mismo, así que siempre queda al menos el Admin que actúa. Un cambio de rol se aplica en
/// el siguiente token (≤ 10 min); un bloqueo revoca además todas las sesiones de inmediato. Un Admin puede
/// restablecer el segundo factor de otra persona que haya perdido el dispositivo y los códigos (M10).
/// </summary>
public sealed class AdminUsersService(UserManager<AppUser> users, AppDbContext db, RefreshTokenService refreshTokens, MfaService mfa, Auditor auditor, TimeProvider clock)
{
    public const int MaxPageSize = 100;

    private static readonly string[] Ranked = [SystemRoles.Admin, SystemRoles.Editor, SystemRoles.Reader];

    public async Task<AdminUserPage> ListAsync(string? query, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var size = Math.Clamp(limit, 1, MaxPageSize);
        var q = db.Users.AsNoTracking().Where(u => u.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToUpperInvariant();
            q = q.Where(u => u.NormalizedEmail!.Contains(term));
        }

        if (Guid.TryParse(cursor, out var after))
        {
            var createdAt = await db.Users.Where(u => u.Id == after).Select(u => (DateTimeOffset?)u.CreatedAt).SingleOrDefaultAsync(cancellationToken)
                ?? throw new DomainException("invalid-cursor", "El cursor no es válido.");
            q = q.Where(u => u.CreatedAt < createdAt || (u.CreatedAt == createdAt && u.Id.CompareTo(after) < 0));
        }

        var page = await q.OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id).Take(size + 1).ToListAsync(cancellationToken);
        var roles = await RolesOfAsync(page.Select(u => u.Id).ToList(), cancellationToken);
        var items = page.Take(size).Select(u => ToDto(u, roles.GetValueOrDefault(u.Id, []))).ToList();
        return new AdminUserPage(items, page.Count > size ? items[^1].Id.ToString() : null);
    }

    public async Task<AdminUserDto> SetRoleAsync(Guid id, string role, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (!Ranked.Contains(role, StringComparer.Ordinal))
        {
            throw new DomainException("invalid-role", $"Rol desconocido: {role}.");
        }

        var user = await FindForChangeAsync(id, actor);
        var current = await users.GetRolesAsync(user);
        var before = Highest(current);
        // Reader es la base de toda cuenta; las políticas ya dejan a un Admin hacer lo de un Editor.
        string[] wanted = role == SystemRoles.Reader ? [SystemRoles.Reader] : [SystemRoles.Reader, role];

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        Check(await users.RemoveFromRolesAsync(user, current.Except(wanted, StringComparer.Ordinal)));
        Check(await users.AddToRolesAsync(user, wanted.Except(current, StringComparer.Ordinal)));
        auditor.Record(actor, "user.role-changed", "user", id.ToString(), new { role = before }, new { role });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToDto(user, wanted);
    }

    public async Task<AdminUserDto> BlockAsync(Guid id, string reason, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var user = await FindForChangeAsync(id, actor);
        if (user.BlockedAt is null)
        {
            user.BlockedAt = clock.GetUtcNow();
            user.BlockedReason = Text.Require(reason, 500, "blocked_reason");
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            Check(await users.UpdateAsync(user));
            await refreshTokens.RevokeAllAsync(user.Id, null, cancellationToken);
            auditor.Record(actor, "user.blocked", "user", id.ToString(), after: new { reason = user.BlockedReason });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return ToDto(user, await users.GetRolesAsync(user));
    }

    public async Task<AdminUserDto> UnblockAsync(Guid id, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var user = await FindForChangeAsync(id, actor);
        if (user.BlockedAt is not null)
        {
            var reason = user.BlockedReason;
            user.BlockedAt = null;
            user.BlockedReason = null;
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            Check(await users.UpdateAsync(user));
            auditor.Record(actor, "user.unblocked", "user", id.ToString(), new { reason });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return ToDto(user, await users.GetRolesAsync(user));
    }

    /// <summary>Quita el segundo factor de otra cuenta y cierra todas sus sesiones; tendrá que configurarlo de nuevo.</summary>
    public async Task<AdminUserDto> ResetMfaAsync(Guid id, AuditActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var user = await FindForChangeAsync(id, actor);
        if (user.TwoFactorEnabled)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await mfa.TurnOffAsync(user, cancellationToken);
            await refreshTokens.RevokeAllAsync(user.Id, null, cancellationToken);
            auditor.Record(actor, "user.mfa-reset", "user", id.ToString());
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return ToDto(user, await users.GetRolesAsync(user));
    }

    private async Task<AppUser> FindForChangeAsync(Guid id, AuditActor actor)
    {
        if (actor.UserId == id)
        {
            throw new DomainException("cannot-modify-self", "No puedes cambiar tu propio rol, bloquearte ni restablecer tu segundo factor.");
        }

        var user = await users.FindByIdAsync(id.ToString());
        return user is null || user.DeletedAt is not null ? throw new NotFoundException("user-not-found", "No existe ese usuario.") : user;
    }

    private async Task<Dictionary<Guid, List<string>>> RolesOfAsync(List<Guid> ids, CancellationToken cancellationToken) =>
        (await db.UserRoles.AsNoTracking()
            .Where(ur => ids.Contains(ur.UserId))
            .Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
            .ToListAsync(cancellationToken))
        .GroupBy(x => x.UserId)
        .ToDictionary(g => g.Key, g => g.Select(x => x.Name!).ToList());

    private static string Highest(IEnumerable<string> roles) => Ranked.FirstOrDefault(roles.Contains) ?? SystemRoles.Reader;

    private static AdminUserDto ToDto(AppUser u, IEnumerable<string> roles) =>
        new(u.Id, u.Email ?? string.Empty, u.DisplayName, Highest(roles), u.EmailConfirmed, u.BlockedAt is not null, u.BlockedReason, u.CreatedAt, u.LastLoginAt, u.TwoFactorEnabled);

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }
}
