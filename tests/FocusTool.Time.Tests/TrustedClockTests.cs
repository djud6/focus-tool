using FocusTool.Time;

namespace FocusTool.Time.Tests;

public class TrustedClockTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    private static TrustedClock Build(
        IEnumerable<ITimeSource> sources,
        FakeMonotonicClock monotonic,
        InMemoryTimeAnchorStore store) =>
        new(sources, monotonic, store);

    private static ITimeSource[] AgreeingOn(DateTimeOffset utc) =>
    [
        FakeTimeSource.Reporting("pinned", utc, authenticated: true),
        FakeTimeSource.Reporting("b", utc.AddMilliseconds(120)),
        FakeTimeSource.Reporting("c", utc.AddMilliseconds(-80))
    ];

    [Fact]
    public async Task TimeIsUntrustedUntilTheFirstSuccessfulSynchronisation()
    {
        var clock = Build(AgreeingOn(Noon), new FakeMonotonicClock(), new InMemoryTimeAnchorStore());

        Assert.Equal(TrustedTimeState.Untrusted, clock.Status.State);
        Assert.Null(clock.TryGetNowUtc());

        await clock.SynchroniseAsync();

        Assert.Equal(TrustedTimeState.Trusted, clock.Status.State);
        Assert.NotNull(clock.TryGetNowUtc());
    }

    [Fact]
    public async Task BetweenSynchronisationsTimeAdvancesWithTheMonotonicCounter()
    {
        var monotonic = new FakeMonotonicClock();
        var clock = Build(AgreeingOn(Noon), monotonic, new InMemoryTimeAnchorStore());

        await clock.SynchroniseAsync();
        var atSync = clock.TryGetNowUtc();

        monotonic.Advance(TimeSpan.FromMinutes(42));

        var later = clock.TryGetNowUtc();

        Assert.NotNull(atSync);
        Assert.NotNull(later);
        Assert.Equal(TimeSpan.FromMinutes(42), later!.Value - atSync!.Value);
    }

    [Fact]
    public async Task SourcesThatCannotBeReachedLeaveTimeUntrusted()
    {
        var clock = Build(
            [
                FakeTimeSource.Unreachable("pinned", authenticated: true),
                FakeTimeSource.Unreachable("b"),
                FakeTimeSource.Unreachable("c")
            ],
            new FakeMonotonicClock(),
            new InMemoryTimeAnchorStore());

        var status = await clock.SynchroniseAsync();

        Assert.Equal(TrustedTimeState.Untrusted, status.State);
        Assert.Equal(TimeAgreementFailure.TooFewResponses, status.LastFailure);
        Assert.Null(clock.TryGetNowUtc());
    }

    [Fact]
    public async Task OneThrowingSourceDoesNotTakeDownTheSynchronisation()
    {
        var clock = Build(
            [
                FakeTimeSource.Reporting("pinned", Noon, authenticated: true),
                FakeTimeSource.Reporting("b", Noon),
                FakeTimeSource.Reporting("c", Noon),
                FakeTimeSource.Throwing("d")
            ],
            new FakeMonotonicClock(),
            new InMemoryTimeAnchorStore());

        var status = await clock.SynchroniseAsync();

        Assert.Equal(TrustedTimeState.Trusted, status.State);
        Assert.Equal(3, status.AgreeingSources);
    }

    /// <summary>
    /// The attack this whole module exists to defeat. Even if every source could be
    /// made to report an earlier time, the high-water mark refuses it.
    /// </summary>
    [Fact]
    public async Task SourcesAgreeingOnAnEarlierTimeAreRefused()
    {
        var reported = Noon;
        var monotonic = new FakeMonotonicClock();
        var store = new InMemoryTimeAnchorStore();

        var clock = Build(
            [
                FakeTimeSource.Mutable("pinned", () => reported, authenticated: true),
                FakeTimeSource.Mutable("b", () => reported),
                FakeTimeSource.Mutable("c", () => reported)
            ],
            monotonic,
            store);

        await clock.SynchroniseAsync();
        Assert.Equal(TrustedTimeState.Trusted, clock.Status.State);

        reported = Noon.AddDays(-3);
        var status = await clock.SynchroniseAsync();

        Assert.Equal(TrustedTimeState.Untrusted, status.State);
        Assert.True(status.RejectedForMovingBackwards);
        Assert.Equal(Noon, store.HighWaterUtc);
    }

    [Fact]
    public async Task TheHighWaterMarkSurvivesARestart()
    {
        var store = new InMemoryTimeAnchorStore();

        var first = Build(AgreeingOn(Noon), new FakeMonotonicClock(), store);
        await first.SynchroniseAsync();

        // A new clock instance, as after a service restart. The anchor is gone but
        // the furthest-forward instant observed is not.
        var second = Build(AgreeingOn(Noon.AddDays(-1)), new FakeMonotonicClock(), store);

        Assert.Null(second.TryGetNowUtc());

        var status = await second.SynchroniseAsync();

        Assert.Equal(TrustedTimeState.Untrusted, status.State);
        Assert.True(status.RejectedForMovingBackwards);
    }

    [Fact]
    public async Task AfterARestartTimeIsUntrustedUntilItResynchronises()
    {
        var store = new InMemoryTimeAnchorStore();

        var first = Build(AgreeingOn(Noon), new FakeMonotonicClock(), store);
        await first.SynchroniseAsync();

        var second = Build(AgreeingOn(Noon.AddHours(1)), new FakeMonotonicClock(), store);

        Assert.Equal(TrustedTimeState.Untrusted, second.Status.State);
        Assert.Null(second.TryGetNowUtc());

        await second.SynchroniseAsync();

        Assert.Equal(TrustedTimeState.Trusted, second.Status.State);
    }

    /// <summary>
    /// The monotonic counter resets at boot, so an anchor from a previous boot
    /// would extrapolate to a wildly wrong time. It must be discarded instead.
    /// </summary>
    [Fact]
    public async Task AnAnchorFromABeforeAReboot_IsDiscardedRatherThanExtrapolated()
    {
        var monotonic = new FakeMonotonicClock();
        monotonic.Advance(TimeSpan.FromHours(5));

        var clock = Build(AgreeingOn(Noon), monotonic, new InMemoryTimeAnchorStore());
        await clock.SynchroniseAsync();

        Assert.NotNull(clock.TryGetNowUtc());

        monotonic.Reboot();

        Assert.Null(clock.TryGetNowUtc());
        Assert.Equal(TrustedTimeState.Untrusted, clock.Status.State);
    }

    [Fact]
    public async Task ForgedUnauthenticatedAgreementIsRefused()
    {
        // Every plain source pointed at a local listener reporting next week.
        var clock = Build(
            [
                FakeTimeSource.Reporting("forged-a", Noon.AddDays(7)),
                FakeTimeSource.Reporting("forged-b", Noon.AddDays(7)),
                FakeTimeSource.Reporting("forged-c", Noon.AddDays(7)),
                FakeTimeSource.Reporting("forged-d", Noon.AddDays(7))
            ],
            new FakeMonotonicClock(),
            new InMemoryTimeAnchorStore());

        var status = await clock.SynchroniseAsync();

        Assert.Equal(TrustedTimeState.Untrusted, status.State);
        Assert.Equal(TimeAgreementFailure.NoAuthenticatedSourceAgreed, status.LastFailure);
    }

    /// <summary>
    /// Without this, one absurd reading would set the high-water mark somewhere no
    /// honest response could ever reach, and every synchronisation afterwards would
    /// be refused for moving backwards. The tool would be permanently bricked by a
    /// single bad answer, which is worse than anything it is defending against.
    /// </summary>
    [Fact]
    public async Task AnAbsurdForwardJumpIsRefusedRatherThanPoisoningTheHighWaterMark()
    {
        var reported = Noon;
        var store = new InMemoryTimeAnchorStore();

        var clock = Build(
            [
                FakeTimeSource.Mutable("pinned", () => reported, authenticated: true),
                FakeTimeSource.Mutable("b", () => reported),
                FakeTimeSource.Mutable("c", () => reported)
            ],
            new FakeMonotonicClock(),
            store);

        await clock.SynchroniseAsync();

        reported = Noon.AddYears(150);
        var status = await clock.SynchroniseAsync();

        Assert.Equal(TrustedTimeState.Untrusted, status.State);
        Assert.True(status.RejectedForJumpingForward);
        Assert.Equal(Noon, store.HighWaterUtc);

        // The decisive part: honest readings still work afterwards.
        reported = Noon.AddHours(1);
        var recovered = await clock.SynchroniseAsync();

        Assert.Equal(TrustedTimeState.Trusted, recovered.State);
    }

    [Fact]
    public async Task ALongButPlausibleAbsenceIsAccepted()
    {
        var reported = Noon;
        var store = new InMemoryTimeAnchorStore();

        var clock = Build(
            [
                FakeTimeSource.Mutable("pinned", () => reported, authenticated: true),
                FakeTimeSource.Mutable("b", () => reported),
                FakeTimeSource.Mutable("c", () => reported)
            ],
            new FakeMonotonicClock(),
            store);

        await clock.SynchroniseAsync();

        // Machine switched off for two months. Unusual, but not absurd.
        reported = Noon.AddDays(60);
        var status = await clock.SynchroniseAsync();

        Assert.Equal(TrustedTimeState.Trusted, status.State);
        Assert.False(status.RejectedForJumpingForward);
    }

    [Fact]
    public async Task SynchronisingPersistsTheHighWaterMark()
    {
        var store = new InMemoryTimeAnchorStore();
        var clock = Build(AgreeingOn(Noon), new FakeMonotonicClock(), store);

        await clock.SynchroniseAsync();

        Assert.Equal(1, store.SaveCount);
        Assert.NotNull(store.HighWaterUtc);
    }
}
