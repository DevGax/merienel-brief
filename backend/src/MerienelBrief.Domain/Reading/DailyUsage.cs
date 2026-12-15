using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Reading;

/// <summary>
/// Consumo diario de un usuario: una única línea temporal compartida por todas sus pestañas y
/// dispositivos (docs/ARCHITECTURE.md §6.3). Solo el reloj del servidor entra aquí.
/// </summary>
/// <remarks>
/// Cada latido cobra el tiempo transcurrido desde el último crédito de <em>cualquier</em> sesión, con dos
/// topes: un hueco mayor que <see cref="ReadingPolicy.MaxGap"/> no se cobra (era inactividad) y ningún
/// latido concede más de <see cref="ReadingPolicy.MaxCredit"/>. Solo la sesión activa consume: el resto
/// recibe <see cref="ReadingState.ActiveElsewhere"/> hasta que toma el relevo.
/// </remarks>
public sealed class DailyUsage
{
    private DailyUsage(Guid userId, DateOnly usageDate)
    {
        UserId = userId;
        UsageDate = usageDate;
    }

    public Guid UserId { get; private set; }

    /// <summary>Fecha local del usuario según su zona horaria efectiva.</summary>
    public DateOnly UsageDate { get; private set; }

    public int ConsumedSeconds { get; private set; }

    /// <summary>
    /// Ancla del reloj: instante hasta el que ya se ha cobrado. <c>null</c> si nadie está leyendo
    /// (el siguiente latido solo ancla).
    /// </summary>
    public DateTimeOffset? LastCreditedAt { get; private set; }

    public Guid? ActiveSessionId { get; private set; }

    public DateTimeOffset? ExhaustedAt { get; private set; }

    public int RemainingSeconds => ReadingPolicy.DailyLimitSeconds - ConsumedSeconds;

    public bool IsExhausted => ExhaustedAt is not null;

    public static DailyUsage Start(Guid userId, DateOnly usageDate)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("invalid_id", "El consumo diario necesita un usuario.");
        }

        return new DailyUsage(userId, usageDate);
    }

    /// <summary>Estado del día visto desde <paramref name="sessionId"/> (o desde fuera de cualquier sesión).</summary>
    public ReadingState StateFor(Guid? sessionId, DateTimeOffset now)
    {
        if (IsExhausted)
        {
            return ReadingState.Exhausted;
        }

        if (!HasLiveActiveSession(now))
        {
            return ReadingState.Available;
        }

        return sessionId is { } id && id == ActiveSessionId ? ReadingState.Active : ReadingState.ActiveElsewhere;
    }

    /// <summary>
    /// Apertura de una sesión: no cobra. Si nadie está leyendo, la sesión nueva pasa a ser la activa y
    /// ancla el reloj, de modo que el primer latido ya cobra el tiempo leído desde la apertura.
    /// Abrir sesiones en bucle no reinicia el ancla de una lectura en curso.
    /// </summary>
    /// <param name="sameClientAsActive">
    /// La sesión activa es de la misma pestaña (el lector pasó a otro artículo): la nueva hereda el
    /// relevo y el tramo leído hasta ahora se cobra, sin reiniciar nada.
    /// </param>
    public ReadingState OpenSession(Guid sessionId, DateTimeOffset now, bool sameClientAsActive = false)
    {
        EnsureNotExhausted();

        if (!HasLiveActiveSession(now))
        {
            ActiveSessionId = sessionId;
            LastCreditedAt = now;
        }
        else if (sameClientAsActive)
        {
            CreditUntil(now);
            if (!IsExhausted)
            {
                ActiveSessionId = sessionId;
            }
        }

        return StateFor(sessionId, now);
    }

    /// <summary>Latido de actividad. Devuelve los segundos cobrados y el estado resultante.</summary>
    /// <param name="takeOver">«Leer aquí»: la sesión toma el relevo aunque otra esté leyendo.</param>
    public (int Credited, ReadingState State) Heartbeat(Guid sessionId, DateTimeOffset now, bool takeOver)
    {
        if (IsExhausted)
        {
            return (0, ReadingState.Exhausted);
        }

        var otherIsReading = HasLiveActiveSession(now) && ActiveSessionId != sessionId;
        if (otherIsReading && !takeOver)
        {
            return (0, ReadingState.ActiveElsewhere);
        }

        // Al tomar el relevo se cobra el tramo de la otra sesión hasta ahora: el tiempo es del usuario, no de la pestaña.
        var credited = CreditUntil(now);
        ActiveSessionId = sessionId;
        return (credited, StateFor(sessionId, now));
    }

    /// <summary>
    /// Pausa (pestaña oculta, sin foco, inactividad o salida del artículo): cobra hasta ahora y suelta el
    /// ancla, de modo que el tiempo en pausa nunca se cobra. Una sesión que no es la activa no altera nada.
    /// </summary>
    public int Pause(Guid sessionId, DateTimeOffset now)
    {
        if (IsExhausted || ActiveSessionId != sessionId)
        {
            return 0;
        }

        var credited = CreditUntil(now);
        LastCreditedAt = null;
        ActiveSessionId = null;
        return credited;
    }

    private bool HasLiveActiveSession(DateTimeOffset now) =>
        ActiveSessionId is not null && LastCreditedAt is { } anchor && now - anchor <= ReadingPolicy.MaxGap;

    private int CreditUntil(DateTimeOffset now)
    {
        if (LastCreditedAt is not { } anchor)
        {
            LastCreditedAt = now;
            return 0;
        }

        var gap = now - anchor;
        if (gap <= TimeSpan.Zero)
        {
            return 0;
        }

        if (gap > ReadingPolicy.MaxGap)
        {
            // Hueco largo: inactividad. Se reancla sin cobrar.
            LastCreditedAt = now;
            return 0;
        }

        int credited;
        if (gap > ReadingPolicy.MaxCredit)
        {
            credited = (int)ReadingPolicy.MaxCredit.TotalSeconds;
            LastCreditedAt = now;
        }
        else
        {
            // Se cobran segundos enteros y la fracción sobrante queda pendiente para el siguiente latido.
            credited = (int)gap.TotalSeconds;
            LastCreditedAt = anchor + TimeSpan.FromSeconds(credited);
        }

        credited = Math.Min(credited, RemainingSeconds);
        ConsumedSeconds += credited;
        if (ConsumedSeconds >= ReadingPolicy.DailyLimitSeconds)
        {
            ExhaustedAt = now;
            ActiveSessionId = null;
        }

        return credited;
    }

    private void EnsureNotExhausted()
    {
        if (IsExhausted)
        {
            throw new DomainException("daily-limit-reached", "Has completado tus diez minutos de hoy.");
        }
    }
}
