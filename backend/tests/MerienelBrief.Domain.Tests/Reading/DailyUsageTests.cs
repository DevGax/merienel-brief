using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Reading;

namespace MerienelBrief.Domain.Tests.Reading;

/// <summary>Pruebas críticas del temporizador (docs/TESTING.md §2) sobre la lógica pura del dominio.</summary>
public sealed class DailyUsageTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid SessionA = Guid.CreateVersion7();
    private static readonly Guid SessionB = Guid.CreateVersion7();

    private static DailyUsage NewUsage() => DailyUsage.Start(Guid.CreateVersion7(), new DateOnly(2026, 12, 15));

    [Fact]
    public void Opening_a_session_credits_nothing_and_makes_it_active()
    {
        var usage = NewUsage();

        var state = usage.OpenSession(SessionA, T0);

        Assert.Equal(ReadingState.Active, state);
        Assert.Equal(0, usage.ConsumedSeconds);
    }

    [Fact]
    public void Heartbeats_every_15_s_for_60_s_credit_60_s()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);

        for (var t = 15; t <= 60; t += 15)
        {
            usage.Heartbeat(SessionA, T0.AddSeconds(t), takeOver: false);
        }

        Assert.InRange(usage.ConsumedSeconds, 58, 62);
    }

    [Fact]
    public void Fractions_of_a_second_are_carried_over_not_lost()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);

        for (var i = 1; i <= 4; i++)
        {
            usage.Heartbeat(SessionA, T0.AddMilliseconds(i * 15_250), takeOver: false);
        }

        Assert.Equal(61, usage.ConsumedSeconds);
    }

    [Fact]
    public void A_five_minute_gap_without_heartbeats_is_not_charged()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);
        usage.Heartbeat(SessionA, T0.AddSeconds(15), takeOver: false);

        var (credited, _) = usage.Heartbeat(SessionA, T0.AddSeconds(15 + 300), takeOver: false);
        usage.Heartbeat(SessionA, T0.AddSeconds(15 + 300 + 15), takeOver: false);

        Assert.Equal(0, credited);
        Assert.Equal(30, usage.ConsumedSeconds);
    }

    [Fact]
    public void A_single_heartbeat_never_credits_more_than_the_maximum()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);

        var (credited, _) = usage.Heartbeat(SessionA, T0.AddSeconds(24), takeOver: false);

        Assert.Equal((int)ReadingPolicy.MaxCredit.TotalSeconds, credited);
    }

    [Fact]
    public void Two_sessions_beating_at_the_same_time_are_charged_real_time_once()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);
        Assert.Equal(ReadingState.ActiveElsewhere, usage.OpenSession(SessionB, T0.AddSeconds(5)));

        // A late en 15, 30, 45, 60; B late desfasado en 7, 22, 37, 52 sin tomar el relevo.
        for (var t = 0; t < 60; t += 15)
        {
            var b = usage.Heartbeat(SessionB, T0.AddSeconds(t + 7), takeOver: false);
            Assert.Equal((0, ReadingState.ActiveElsewhere), b);
            usage.Heartbeat(SessionA, T0.AddSeconds(t + 15), takeOver: false);
        }

        Assert.Equal(60, usage.ConsumedSeconds);
    }

    [Fact]
    public void Taking_over_charges_the_shared_timeline_without_doubling()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);
        usage.Heartbeat(SessionA, T0.AddSeconds(15), takeOver: false);

        var (credited, state) = usage.Heartbeat(SessionB, T0.AddSeconds(20), takeOver: true);
        var a = usage.Heartbeat(SessionA, T0.AddSeconds(30), takeOver: false);
        usage.Heartbeat(SessionB, T0.AddSeconds(35), takeOver: false);

        Assert.Equal((5, ReadingState.Active), (credited, state));
        Assert.Equal((0, ReadingState.ActiveElsewhere), a);
        Assert.Equal(35, usage.ConsumedSeconds);
    }

    [Fact]
    public void Another_session_takes_over_automatically_when_the_active_one_goes_silent()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);
        usage.Heartbeat(SessionA, T0.AddSeconds(15), takeOver: false);

        // A deja de latir (pestaña cerrada sin aviso). Pasado el hueco máximo, B lee sin pedir relevo.
        var (credited, state) = usage.Heartbeat(SessionB, T0.AddSeconds(15 + 26), takeOver: false);

        Assert.Equal((0, ReadingState.Active), (credited, state));
        Assert.Equal(15, usage.ConsumedSeconds);
    }

    [Fact]
    public void Pausing_charges_up_to_now_and_the_paused_time_is_never_charged()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);
        usage.Heartbeat(SessionA, T0.AddSeconds(15), takeOver: false);

        var paused = usage.Pause(SessionA, T0.AddSeconds(20));
        // Vuelve 10 s después (dentro del hueco máximo): el primer latido solo ancla.
        var (credited, state) = usage.Heartbeat(SessionA, T0.AddSeconds(30), takeOver: false);
        usage.Heartbeat(SessionA, T0.AddSeconds(45), takeOver: false);

        Assert.Equal(5, paused);
        Assert.Equal((0, ReadingState.Active), (credited, state));
        Assert.Equal(35, usage.ConsumedSeconds);
    }

    [Fact]
    public void A_pause_from_a_session_that_is_not_active_changes_nothing()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);
        usage.OpenSession(SessionB, T0.AddSeconds(1));

        Assert.Equal(0, usage.Pause(SessionB, T0.AddSeconds(10)));
        usage.Heartbeat(SessionA, T0.AddSeconds(15), takeOver: false);

        Assert.Equal(15, usage.ConsumedSeconds);
    }

    [Fact]
    public void Opening_another_article_in_the_same_tab_hands_over_without_resetting_the_clock()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);
        usage.Heartbeat(SessionA, T0.AddSeconds(15), takeOver: false);

        var state = usage.OpenSession(SessionB, T0.AddSeconds(20), sameClientAsActive: true);
        usage.Heartbeat(SessionB, T0.AddSeconds(35), takeOver: false);

        Assert.Equal(ReadingState.Active, state);
        Assert.Equal(35, usage.ConsumedSeconds);
        Assert.Equal((0, ReadingState.ActiveElsewhere), usage.Heartbeat(SessionA, T0.AddSeconds(36), takeOver: false));
    }

    [Fact]
    public void Reopening_sessions_in_a_loop_does_not_reset_the_clock()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);

        for (var t = 3; t < 15; t += 3)
        {
            usage.OpenSession(Guid.CreateVersion7(), T0.AddSeconds(t));
        }

        usage.Heartbeat(SessionA, T0.AddSeconds(15), takeOver: false);

        Assert.Equal(15, usage.ConsumedSeconds);
    }

    [Fact]
    public void Exhaustion_happens_at_exactly_600_s_and_blocks_everything()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);

        var t = 0;
        while (!usage.IsExhausted)
        {
            t += 15;
            usage.Heartbeat(SessionA, T0.AddSeconds(t), takeOver: false);
        }

        Assert.Equal(ReadingPolicy.DailyLimitSeconds, usage.ConsumedSeconds);
        Assert.Equal(600, t);
        Assert.Equal(0, usage.RemainingSeconds);
        Assert.Equal(T0.AddSeconds(600), usage.ExhaustedAt);
        Assert.Equal((0, ReadingState.Exhausted), usage.Heartbeat(SessionA, T0.AddSeconds(615), takeOver: true));
        Assert.Equal(ReadingState.Exhausted, usage.StateFor(SessionA, T0.AddSeconds(615)));
        var ex = Assert.Throws<DomainException>(() => usage.OpenSession(SessionB, T0.AddSeconds(620)));
        Assert.Equal("daily-limit-reached", ex.Code);
    }

    [Fact]
    public void The_last_credit_is_capped_at_the_remaining_time()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);
        var t = 0;
        for (var i = 0; i < 39; i++)
        {
            t += 15;
            usage.Heartbeat(SessionA, T0.AddSeconds(t), takeOver: false);
        }

        Assert.Equal(585, usage.ConsumedSeconds);
        var (credited, state) = usage.Heartbeat(SessionA, T0.AddSeconds(t + 20), takeOver: false);

        Assert.Equal((15, ReadingState.Exhausted), (credited, state));
        Assert.Equal(600, usage.ConsumedSeconds);
    }

    [Fact]
    public void State_is_available_when_nobody_is_reading()
    {
        var usage = NewUsage();
        usage.OpenSession(SessionA, T0);

        Assert.Equal(ReadingState.Active, usage.StateFor(SessionA, T0.AddSeconds(10)));
        Assert.Equal(ReadingState.ActiveElsewhere, usage.StateFor(null, T0.AddSeconds(10)));
        Assert.Equal(ReadingState.Available, usage.StateFor(null, T0.AddSeconds(60)));
    }
}
