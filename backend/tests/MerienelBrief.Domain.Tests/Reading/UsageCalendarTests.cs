using MerienelBrief.Domain.Accounts;
using MerienelBrief.Domain.Reading;

namespace MerienelBrief.Domain.Tests.Reading;

/// <summary>Prueba crítica 7: el día de lectura cambia a la medianoche local, también en días con cambio de hora.</summary>
public sealed class UsageCalendarTests
{
    private static readonly TimeZoneSchedule Madrid = TimeZoneSchedule.Initial("Europe/Madrid");

    [Theory]
    // Invierno (UTC+1): la medianoche local son las 23:00 UTC.
    [InlineData("2026-12-15T22:59:59Z", "2026-12-15")]
    [InlineData("2026-12-15T23:00:00Z", "2026-12-16")]
    // Domingo 28/03/2027: a las 02:00 se adelanta a las 03:00. La medianoche que lo abre sigue siendo UTC+1.
    [InlineData("2027-03-27T22:59:59Z", "2027-03-27")]
    [InlineData("2027-03-27T23:00:00Z", "2027-03-28")]
    // Ese mismo día dura 23 h: la siguiente medianoche ya es UTC+2.
    [InlineData("2027-03-28T21:59:59Z", "2027-03-28")]
    [InlineData("2027-03-28T22:00:00Z", "2027-03-29")]
    // Domingo 31/10/2027: a las 03:00 se retrasa a las 02:00; ese día dura 25 h.
    [InlineData("2027-10-30T21:59:59Z", "2027-10-30")]
    [InlineData("2027-10-30T22:00:00Z", "2027-10-31")]
    [InlineData("2027-10-31T22:59:59Z", "2027-10-31")]
    [InlineData("2027-10-31T23:00:00Z", "2027-11-01")]
    public void The_usage_date_follows_local_midnight(string utc, string expected)
    {
        var now = DateTimeOffset.Parse(utc, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), UsageCalendar.UsageDate(Madrid, now));
    }

    [Fact]
    public void The_next_reset_is_the_next_local_midnight_even_across_a_dst_change()
    {
        var now = new DateTimeOffset(2027, 3, 28, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateTimeOffset(2027, 3, 28, 22, 0, 0, TimeSpan.Zero), UsageCalendar.NextReset(Madrid, now));
    }

    [Fact]
    public void A_time_zone_change_does_not_start_a_new_day_immediately()
    {
        // 23:30 en Madrid; pedir Pacific/Kiritimati (UTC+14, ya es «mañana» allí) no da un día nuevo ahora.
        var now = new DateTimeOffset(2026, 12, 15, 22, 30, 0, TimeSpan.Zero);
        var schedule = Madrid.RequestChange("Pacific/Kiritimati", now);

        Assert.Equal(new DateOnly(2026, 12, 15), UsageCalendar.UsageDate(schedule, now));
        Assert.Equal(new DateOnly(2026, 12, 15), UsageCalendar.UsageDate(schedule, now.AddMinutes(29)));
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 23, 0, 0, TimeSpan.Zero), UsageCalendar.NextReset(schedule, now));
    }
}
