namespace MerienelBrief.Domain.Reading;

/// <summary>
/// Constantes del límite diario (docs/ARCHITECTURE.md §6). Son parte de la promesa del producto
/// («diez minutos al día»), por eso viven en el dominio y no en configuración.
/// </summary>
public static class ReadingPolicy
{
    /// <summary>Tiempo de lectura activo por usuario y día.</summary>
    public const int DailyLimitSeconds = 600;

    /// <summary>Cada cuánto late el cliente mientras el lector está activo.</summary>
    public const int HeartbeatIntervalSeconds = 15;

    /// <summary>El cliente deja de latir tras este tiempo sin interacción.</summary>
    public const int InactivityThresholdSeconds = 60;

    /// <summary>Un hueco mayor entre latidos es inactividad: no se cobra y el latido solo ancla el reloj.</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(25);

    /// <summary>Crédito máximo que puede conceder un único latido.</summary>
    public static readonly TimeSpan MaxCredit = TimeSpan.FromSeconds(20);
}
