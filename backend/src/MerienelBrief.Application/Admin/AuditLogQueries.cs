using MerienelBrief.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Admin;

public sealed record AuditLogDto(
    long Id,
    DateTimeOffset OccurredAt,
    Guid? ActorId,
    string ActorRole,
    string Action,
    string EntityType,
    string EntityId,
    string? Before,
    string? After,
    string? Ip,
    string? CorrelationId);

public sealed record AuditLogPage(IReadOnlyList<AuditLogDto> Items, string? NextCursor);

/// <summary>Lectura de la auditoría (Admin). No hay operación de escritura expuesta.</summary>
public sealed class AuditLogQueries(IAppDbContext db)
{
    public const int MaxPageSize = 100;

    public async Task<AuditLogPage> ListAsync(string? entityType, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var size = Math.Clamp(limit, 1, MaxPageSize);
        var query = db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(entityType))
        {
            query = query.Where(a => a.EntityType == entityType);
        }

        if (long.TryParse(cursor, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var before))
        {
            query = query.Where(a => a.Id < before);
        }

        var rows = await query.OrderByDescending(a => a.Id).Take(size + 1)
            .Select(a => new AuditLogDto(a.Id, a.OccurredAt, a.ActorId, a.ActorRole, a.Action, a.EntityType, a.EntityId, a.Before, a.After, a.Ip, a.CorrelationId))
            .ToListAsync(cancellationToken);
        var page = rows.Take(size).ToList();
        return new AuditLogPage(page, rows.Count > size ? page[^1].Id.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
    }
}
