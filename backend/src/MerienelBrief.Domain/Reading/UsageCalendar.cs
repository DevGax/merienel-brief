using MerienelBrief.Domain.Accounts;

namespace MerienelBrief.Domain.Reading;

/// <summary>Día de lectura de un usuario: la fecha local en su zona horaria efectiva, con el reloj del servidor.</summary>
public static class UsageCalendar
{
    public static DateOnly UsageDate(TimeZoneSchedule schedule, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(schedule.EffectiveAt(now));
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
    }

    /// <summary>Instante en que empieza el siguiente día de lectura (medianoche local, tenga o no cambio de hora).</summary>
    public static DateTimeOffset NextReset(TimeZoneSchedule schedule, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        return TimeZoneSchedule.NextMidnight(schedule.EffectiveAt(now), now);
    }
}
