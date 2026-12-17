namespace MerienelBrief.Domain.Reading;

/// <summary>
/// Qué cuesta leer el cuerpo de un artículo del archivo (docs/PRODUCT.md §5.3, ADR-005). Los listados,
/// titulares y resúmenes son siempre libres.
/// </summary>
public enum ArchiveReadingPolicy
{
    /// <summary>Consume de los mismos 600 s del día que la edición vigente.</summary>
    SharedDailyBudget,

    /// <summary>Lectura libre, sin temporizador.</summary>
    Unlimited,
}
