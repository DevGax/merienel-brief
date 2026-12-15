using MerienelBrief.Domain.Accounts;
using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Tests.Accounts;

public sealed class TimeZoneScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero); // 11:00 en Madrid

    [Fact]
    public void A_change_takes_effect_at_the_next_local_midnight_of_the_current_zone()
    {
        var schedule = TimeZoneSchedule.Initial("Europe/Madrid").RequestChange("America/New_York", Now);

        Assert.Equal("America/New_York", schedule.Pending);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 23, 0, 0, TimeSpan.Zero), schedule.PendingEffectiveAt); // 00:00 CET
        Assert.Equal("Europe/Madrid", schedule.EffectiveAt(Now));
        Assert.Equal("Europe/Madrid", schedule.EffectiveAt(new DateTimeOffset(2026, 12, 15, 22, 59, 59, TimeSpan.Zero)));
        Assert.Equal("America/New_York", schedule.EffectiveAt(new DateTimeOffset(2026, 12, 15, 23, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void A_second_change_within_seven_days_is_rejected()
    {
        var schedule = TimeZoneSchedule.Initial("Europe/Madrid").RequestChange("Asia/Tokyo", Now);

        var ex = Assert.Throws<DomainException>(() => schedule.RequestChange("America/New_York", Now.AddDays(6)));
        Assert.Equal("time-zone-change-too-soon", ex.Code);
    }

    [Fact]
    public void A_change_is_allowed_again_after_seven_days()
    {
        var schedule = TimeZoneSchedule.Initial("Europe/Madrid")
            .RequestChange("Asia/Tokyo", Now)
            .RequestChange("America/New_York", Now.AddDays(7));

        Assert.Equal("Asia/Tokyo", schedule.Current);
        Assert.Equal("America/New_York", schedule.Pending);
    }

    [Fact]
    public void Requesting_the_current_zone_cancels_a_pending_change()
    {
        var schedule = TimeZoneSchedule.Initial("Europe/Madrid")
            .RequestChange("Asia/Tokyo", Now)
            .RequestChange("Europe/Madrid", Now.AddHours(1));

        Assert.Null(schedule.Pending);
        Assert.Equal("Europe/Madrid", schedule.EffectiveAt(Now.AddDays(2)));
    }

    [Fact]
    public void The_initial_zone_does_not_count_as_a_change()
    {
        var schedule = TimeZoneSchedule.Initial("Europe/Madrid").RequestChange("Europe/London", Now);

        Assert.Equal("Europe/London", schedule.Pending);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Marte/Olympus")]
    [InlineData("Romance Standard Time")] // identificador de Windows, no IANA
    public void Rejects_unknown_or_non_iana_zones(string zone)
    {
        var ex = Assert.Throws<DomainException>(() => TimeZoneSchedule.Initial(zone));
        Assert.Equal("invalid-time-zone", ex.Code);
    }

    [Fact]
    public void Next_midnight_skips_a_daylight_saving_gap_at_midnight()
    {
        // America/Santiago adelanta la hora a las 00:00 del primer domingo de septiembre (2026-09-06):
        // las 00:00 locales no existen y el día empieza a la 01:00 (UTC-3).
        var before = new DateTimeOffset(2026, 9, 5, 15, 0, 0, TimeSpan.Zero);

        var midnight = TimeZoneSchedule.NextMidnight("America/Santiago", before);

        Assert.Equal(new DateTimeOffset(2026, 9, 6, 4, 0, 0, TimeSpan.Zero), midnight);
    }
}
