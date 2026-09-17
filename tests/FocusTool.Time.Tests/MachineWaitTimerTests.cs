using FocusTool.Time;

namespace FocusTool.Time.Tests;

public class MachineWaitTimerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 9, 17, 9, 0, 0, TimeSpan.Zero);

    private static long Ticks(TimeSpan span) => span.Ticks;

    [Fact]
    public void CountsTimeWithNoInternetAtAll()
    {
        var timer = MachineWaitTimer.Start(Ticks(TimeSpan.FromHours(1)), trustedNowUtc: null);

        var after = timer.Advance(Ticks(TimeSpan.FromHours(1) + TimeSpan.FromDays(3)), trustedNowUtc: null);

        Assert.Equal(TimeSpan.FromDays(3), after.Timer.Elapsed);
        Assert.False(after.RebootDetected);
    }

    [Fact]
    public void MovingTheSystemClockHasNoInputToAffect()
    {
        // The timer never reads a wall clock. Ten minutes on the monotonic counter is
        // ten minutes, whatever the Windows clock was set to during them.
        var timer = MachineWaitTimer.Start(0, null);

        var after = timer.Advance(Ticks(TimeSpan.FromMinutes(10)), null);

        Assert.Equal(TimeSpan.FromMinutes(10), after.Timer.Elapsed);
    }

    [Fact]
    public void AccumulatesAcrossManyReadings()
    {
        var timer = MachineWaitTimer.Start(0, null);
        for (var minute = 1; minute <= 120; minute++)
        {
            timer = timer.Advance(Ticks(TimeSpan.FromMinutes(minute)), null).Timer;
        }

        Assert.Equal(TimeSpan.FromHours(2), timer.Elapsed);
    }

    [Fact]
    public void AfterARebootOfflineOnlyTheTimeSinceBootCounts()
    {
        // Ran for 10 hours of uptime, then the machine was off for an unknown time
        // and has now been up for 2 hours.
        var timer = MachineWaitTimer.Start(Ticks(TimeSpan.FromHours(5)), null)
            .Advance(Ticks(TimeSpan.FromHours(10)), null).Timer;

        var after = timer.Advance(Ticks(TimeSpan.FromHours(2)), null);

        Assert.True(after.RebootDetected);
        Assert.Equal(TimeSpan.FromHours(5) + TimeSpan.FromHours(2), after.Timer.Elapsed);
    }

    [Fact]
    public void TrustedTimeCreditsTheHoursTheMachineWasOff()
    {
        var timer = MachineWaitTimer.Start(Ticks(TimeSpan.FromHours(1)), T0);

        // 8 hours of uptime, then off overnight, then back on for 1 hour and online.
        timer = timer.Advance(Ticks(TimeSpan.FromHours(9)), T0.AddHours(8)).Timer;
        var after = timer.Advance(Ticks(TimeSpan.FromHours(1)), T0.AddHours(8 + 10 + 1));

        Assert.True(after.RebootDetected);
        Assert.Equal(TimeSpan.FromHours(10), after.CreditedFromTrustedTime);
        Assert.Equal(TimeSpan.FromHours(19), after.Timer.Elapsed);
    }

    [Fact]
    public void TrustedTimeNeverCountsTheSameStretchTwice()
    {
        var timer = MachineWaitTimer.Start(0, T0);

        // Online the whole time: the monotonic clock already counted it all.
        timer = timer.Advance(Ticks(TimeSpan.FromHours(4)), T0.AddHours(4)).Timer;
        var after = timer.Advance(Ticks(TimeSpan.FromHours(6)), T0.AddHours(6));

        Assert.Equal(TimeSpan.Zero, after.CreditedFromTrustedTime);
        Assert.Equal(TimeSpan.FromHours(6), after.Timer.Elapsed);
    }

    [Fact]
    public void AnOfflineStretchIsToppedUpWhenTheConnectionReturns()
    {
        // Online at the start, then offline through a reboot, then online again.
        var timer = MachineWaitTimer.Start(0, T0)
            .Advance(Ticks(TimeSpan.FromHours(2)), T0.AddHours(2)).Timer   // online
            .Advance(Ticks(TimeSpan.FromHours(1)), null).Timer             // rebooted, offline
            .Advance(Ticks(TimeSpan.FromHours(3)), null).Timer;            // still offline

        // Real time now: 2h, then off for 5h, then up for 3h and back online.
        var after = timer.Advance(Ticks(TimeSpan.FromHours(3)), T0.AddHours(2 + 5 + 3));

        Assert.Equal(TimeSpan.FromHours(10), after.Timer.Elapsed);
    }

    [Fact]
    public void AWeekOffIsCappedPerGap()
    {
        var timer = MachineWaitTimer.Start(Ticks(TimeSpan.FromHours(1)), T0);

        var after = timer.Advance(Ticks(TimeSpan.FromMinutes(5)), T0.AddDays(7));

        Assert.True(after.TopUpCapped);
        Assert.Equal(MachineWaitTimer.MaxTopUp, after.CreditedFromTrustedTime);
        Assert.Equal(TimeSpan.FromMinutes(5) + MachineWaitTimer.MaxTopUp, after.Timer.Elapsed);
    }

    [Fact]
    public void TrustedTimeGoingBackwardsCreditsNothingAndKeepsTheBaseline()
    {
        var timer = MachineWaitTimer.Start(0, T0.AddHours(5));

        var after = timer.Advance(Ticks(TimeSpan.FromHours(1)), T0);

        Assert.Equal(TimeSpan.FromHours(1), after.Timer.Elapsed);
        Assert.Equal(T0.AddHours(5), after.Timer.LastTrustedUtc);
    }
}
