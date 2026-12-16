using System.Text.Json;
using MerienelBrief.Application.Abstractions;
using MerienelBrief.Domain.Audit;

namespace MerienelBrief.Application.Common;

/// <summary>
/// Añade registros de auditoría al cambio en curso: se guardan en la misma transacción que la acción
/// auditada (quien llama hace <c>SaveChanges</c>), así no hay acción sin registro ni registro sin acción.
/// </summary>
public sealed class Auditor(IAppDbContext db, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Record(AuditActor actor, string action, string entityType, string entityId, object? before = null, object? after = null) =>
        db.AuditLogs.Add(AuditLog.Record(actor, action, entityType, entityId, Serialize(before), Serialize(after), clock.GetUtcNow()));

    private static string? Serialize(object? value) => value is null ? null : JsonSerializer.Serialize(value, value.GetType(), Json);
}
