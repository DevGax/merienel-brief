namespace MerienelBrief.Domain.Reading;

/// <summary>Estado de lectura del día tal como lo ve una sesión concreta.</summary>
public enum ReadingState
{
    /// <summary>Queda tiempo y nadie está leyendo ahora mismo.</summary>
    Available,

    /// <summary>Esta sesión es la que consume el tiempo.</summary>
    Active,

    /// <summary>Otra pestaña o dispositivo está leyendo; esta sesión no consume.</summary>
    ActiveElsewhere,

    /// <summary>Se han agotado los 600 s del día.</summary>
    Exhausted,
}
