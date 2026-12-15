namespace MerienelBrief.Domain.Common;

/// <summary>
/// Base de entidades mutables con identificador UUID v7 y campos de auditoría.
/// Los campos de auditoría los rellena la infraestructura al guardar.
/// </summary>
public abstract class AuditableEntity
{
    protected AuditableEntity(Guid id) => Id = id;

    public Guid Id { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
