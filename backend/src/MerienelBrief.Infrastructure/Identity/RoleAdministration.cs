using MerienelBrief.Application.Common;
using MerienelBrief.Domain.Audit;
using MerienelBrief.Domain.Common;
using MerienelBrief.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace MerienelBrief.Infrastructure.Identity;

/// <summary>
/// Concesión de roles desde la línea de comandos (<c>--grant-role</c>): es la forma de crear el primer
/// administrador. La concesión y su registro de auditoría van en la misma transacción.
/// </summary>
public sealed class RoleAdministration(UserManager<AppUser> users, AppDbContext db, Auditor auditor)
{
    /// <returns><c>false</c> si el usuario ya tenía el rol.</returns>
    public async Task<bool> GrantAsync(string email, string role, CancellationToken cancellationToken)
    {
        if (!SystemRoles.All.Any(r => string.Equals(r.Name, role, StringComparison.Ordinal)))
        {
            throw new DomainException("invalid-role", $"Rol desconocido: {role}. Válidos: {string.Join(", ", SystemRoles.All.Select(r => r.Name))}.");
        }

        var user = await users.FindByEmailAsync(email) ?? throw new NotFoundException("user-not-found", "No hay ninguna cuenta con ese correo.");
        if (await users.IsInRoleAsync(user, role))
        {
            return false;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var result = await users.AddToRoleAsync(user, role);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
        }

        auditor.Record(AuditActor.Cli("--grant-role"), "user.role-granted", "user", user.Id.ToString(), after: new { role });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
