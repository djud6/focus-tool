using FocusTool.Time;

namespace FocusTool.Time.Tests;

/// <summary>A trusted clock whose answer the test sets directly.</summary>
internal sealed class StubTrustedClock : ITrustedClock
{
    public DateTimeOffset? Now { get; set; }

    public TrustedTimeStatus Status => new()
    {
        State = Now is null ? TrustedTimeState.Untrusted : TrustedTimeState.Trusted,
        NowUtc = Now
    };

    public DateTimeOffset? TryGetNowUtc() => Now;

    public Task<TrustedTimeStatus> SynchroniseAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Status);
}

public class ScheduleClockTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TrustedTimeIsUsedWhenAvailable()
    {
        var clock = new ScheduleClock(new StubTrustedClock { Now = Noon });

        var reading = clock.Now();

        Assert.Equal(Noon, reading.Utc);
        Assert.True(reading.FromTrustedSource);
    }

    [Fact]
    public void TheMachineClockIsUsedWhenTrustedTimeIsNotAvailable()
    {
        var clock = new ScheduleClock(new StubTrustedClock { Now = null });

        var reading = clock.Now();

        // The whole point of the fallback: a schedule still gets an answer after an
        // offline reboot, rather than every window failing closed until a network
        // appears. The reading is always flagged so the caller has to record it.
        Assert.False(reading.FromTrustedSource);
        Assert.NotEqual(default, reading.Utc);
    }

    [Fact]
    public void TheFallbackIsFlaggedEveryTimeItHappens()
    {
        var trusted = new StubTrustedClock { Now = null };
        var clock = new ScheduleClock(trusted);

        Assert.False(clock.Now().FromTrustedSource);
        Assert.False(clock.Now().FromTrustedSource);

        // And stops being flagged the moment real time is back, with no reset call,
        // because the flag is read from the clock rather than remembered.
        trusted.Now = Noon;
        Assert.True(clock.Now().FromTrustedSource);
    }

    [Fact]
    public void DriftIsPositiveWhenTheMachineIsAheadOfRealTime()
    {
        var clock = new ScheduleClock(new StubTrustedClock { Now = Noon });

        // Trusted time four hours behind the machine means the machine is four hours
        // ahead, which is the shape of the abuse this measurement exists to catch:
        // winding the clock forward to open an evening window in the afternoon.
        var drift = clock.DriftFrom(DateTimeOffset.UtcNow.AddHours(-4));

        Assert.True(drift > TimeSpan.FromHours(3.9), $"expected about four hours, got {drift}");
        Assert.True(drift < TimeSpan.FromHours(4.1), $"expected about four hours, got {drift}");
    }

    [Fact]
    public void DriftIsNegligibleAgainstAnHonestClock()
    {
        var clock = new ScheduleClock(new StubTrustedClock { Now = Noon });

        var drift = clock.DriftFrom(DateTimeOffset.UtcNow);

        // An accurate machine must not produce an entry in the Insight Log. The
        // enforcement loop's tolerance is two minutes; this is well inside it.
        Assert.True(drift.Duration() < TimeSpan.FromSeconds(5), $"unexpected drift {drift}");
    }

    [Fact]
    public void ATrustedClockIsRequired()
    {
        Assert.Throws<ArgumentNullException>(() => new ScheduleClock(null!));
    }
}
