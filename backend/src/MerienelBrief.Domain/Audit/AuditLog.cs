using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Audit;

/// <summary>Quién hace una acción auditada: un usuario (con su rol, IP y correlación) o el propio sistema.</summary>
public sealed record AuditActor(Guid? UserId, string Role, string? Ip, string? CorrelationId)
{
    public static readonly AuditActor System = new(null, "System", null, null);

    public static AuditActor Cli(string command) => new(null, "Cli", null, command);
}

/// <summary>
/// Registro de auditoría, solo de inserción: la aplicación nunca lo modifica ni lo borra
/// (CLAUDE.md: toda acción administrativa genera <c>audit_logs</c>).
/// </summary>
public sealed class AuditLog
{
    public const int ActionMaxLength = 100;
    public const int EntityTypeMaxLength = 100;
    public const int EntityIdMaxLength = 100;

    private AuditLog()
    {
    }

    public long Id { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public Guid? ActorId { get; private set; }

    public string ActorRole { get; private set; } = string.Empty;

    public string Action { get; private set; } = string.Empty;

    public string EntityType { get; private set; } = string.Empty;

    public string EntityId { get; private set; } = string.Empty;

    public string? Before { get; private set; }

    public string? After { get; private set; }

    public string? Ip { get; private set; }

    public string? CorrelationId { get; private set; }

    public static AuditLog Record(AuditActor actor, string action, string entityType, string entityId, string? before, string? after, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return new AuditLog
        {
            OccurredAt = now,
            ActorId = actor.UserId,
            ActorRole = actor.Role,
            Action = Text.Require(action, ActionMaxLength, "action"),
            EntityType = Text.Require(entityType, EntityTypeMaxLength, "entity_type"),
            EntityId = Text.Require(entityId, EntityIdMaxLength, "entity_id"),
            Before = before,
            After = after,
            Ip = actor.Ip,
            CorrelationId = actor.CorrelationId,
        };
    }
}
