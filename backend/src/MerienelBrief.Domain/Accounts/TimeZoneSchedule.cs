using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Accounts;

/// <summary>
/// Zona horaria de un usuario y su cambio programado (docs/SECURITY.md §7): un cambio no reinicia el
/// día de lectura en curso, sino que entra en vigor en la siguiente medianoche de la zona actual,
/// y solo se permite un cambio cada <see cref="MinimumInterval"/>.
/// </summary>
public sealed record TimeZoneSchedule(
    string Current,
    string? Pending,
    DateTimeOffset? PendingEffectiveAt,
    DateTimeOffset? LastChangedAt)
{
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromDays(7);

    /// <summary>Zona horaria inicial (alta de cuenta): no cuenta como cambio.</summary>
    public static TimeZoneSchedule Initial(string timeZone) =>
        new(EnsureValid(timeZone), null, null, null);

    /// <summary>Zona horaria que rige en el instante <paramref name="now"/>.</summary>
    public string EffectiveAt(DateTimeOffset now) =>
        Pending is not null && PendingEffectiveAt is { } at && now >= at ? Pending : Current;

    /// <summary>Consolida un cambio pendiente que ya ha entrado en vigor.</summary>
    public TimeZoneSchedule Settle(DateTimeOffset now) =>
        Pending is not null && PendingEffectiveAt is { } at && now >= at
            ? this with { Current = Pending, Pending = null, PendingEffectiveAt = null }
            : this;

    /// <summary>Solicita un cambio. Devolver la misma zona vigente cancela un cambio pendiente.</summary>
    /// <exception cref="DomainException">Zona no válida o cambio antes de que pasen 7 días desde el anterior.</exception>
    public TimeZoneSchedule RequestChange(string requested, DateTimeOffset now)
    {
        EnsureValid(requested);
        var settled = Settle(now);

        if (string.Equals(requested, settled.Current, StringComparison.Ordinal))
        {
            return settled with { Pending = null, PendingEffectiveAt = null };
        }

        if (string.Equals(requested, settled.Pending, StringComparison.Ordinal))
        {
            return settled;
        }

        if (settled.LastChangedAt is { } last && now - last < MinimumInterval)
        {
            throw new DomainException(
                "time-zone-change-too-soon",
                $"Solo se puede cambiar la zona horaria una vez cada 7 días. Podrás hacerlo a partir del {last + MinimumInterval:yyyy-MM-dd HH:mm} UTC.");
        }

        return settled with
        {
            Pending = requested,
            PendingEffectiveAt = NextMidnight(settled.Current, now),
            LastChangedAt = now,
        };
    }

    /// <summary>Comprueba que el identificador es una zona IANA conocida por el sistema.</summary>
    public static string EnsureValid(string timeZone)
    {
        if (string.IsNullOrWhiteSpace(timeZone)
            || !TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone)
            || !zone.HasIanaId)
        {
            throw new DomainException("invalid-time-zone", "La zona horaria no es un identificador IANA válido (p. ej. Europe/Madrid).");
        }

        return timeZone;
    }

    /// <summary>Primer instante del día siguiente en la zona indicada (salta huecos de cambio de hora).</summary>
    public static DateTimeOffset NextMidnight(string timeZone, DateTimeOffset now)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var candidate = local.Date.AddDays(1);
        while (zone.IsInvalidTime(candidate))
        {
            candidate = candidate.AddMinutes(30);
        }

        var offset = zone.IsAmbiguousTime(candidate)
            ? zone.GetAmbiguousTimeOffsets(candidate).Max()
            : zone.GetUtcOffset(candidate);
        return new DateTimeOffset(candidate, offset).ToUniversalTime();
    }
}
