using FocusTool.Enforcement.Browser;
using FocusTool.Time;

namespace FocusTool.Enforcement.Tests;

public class PerBrowserLivenessTests
{
    private sealed class Clock : FocusTool.Time.IMonotonicClock
    {
        public long Ticks { get; set; } = TimeSpan.FromHours(1).Ticks;
    }

    [Fact]
    public void RemovingItFromChromeLeavesEdgeAlone()
    {
        var clock = new Clock();
        var liveness = new ExtensionLiveness(clock);

        liveness.RecordBeat(ManagedBrowser.Edge);
        liveness.RecordBeat(ManagedBrowser.Chrome);
        liveness.RecordRemoved(ManagedBrowser.Chrome);

        Assert.Equal(ExtensionPresence.Present,
            liveness.Evaluate(ManagedBrowser.Edge, running: true, InstallProbeResult.Installed));
        Assert.Equal(ExtensionPresence.Missing,
            liveness.Evaluate(ManagedBrowser.Chrome, running: true, InstallProbeResult.Installed));
    }

    [Fact]
    public void ACheckInFromEdgeDoesNotVouchForChrome()
    {
        var clock = new Clock();
        var liveness = new ExtensionLiveness(clock);

        liveness.Evaluate(ManagedBrowser.Chrome, running: true, InstallProbeResult.Unknown);
        clock.Ticks += ExtensionLiveness.StartupGrace.Ticks;
        liveness.RecordBeat(ManagedBrowser.Edge);

        Assert.Equal(ExtensionPresence.Missing,
            liveness.Evaluate(ManagedBrowser.Chrome, running: true, InstallProbeResult.Unknown));
    }
}

internal sealed class SteppingClock : IMonotonicClock
{
    public long Ticks { get; set; } = TimeSpan.FromHours(1).Ticks;

    public void Advance(TimeSpan by) => Ticks += by.Ticks;
}

public class ExtensionLivenessTests
{
    private readonly SteppingClock _clock = new();
    private readonly ExtensionLiveness _liveness;

    public ExtensionLivenessTests() => _liveness = new ExtensionLiveness(_clock);

    private ExtensionPresence Running(InstallProbeResult probe = InstallProbeResult.Installed) =>
        _liveness.Evaluate(edgeRunning: true, probe);

    [Fact]
    public void ANewlyStartedEdgeGetsAMomentToCheckIn()
    {
        Assert.Equal(ExtensionPresence.Starting, Running());

        _clock.Advance(TimeSpan.FromSeconds(5));
        _liveness.RecordBeat();

        Assert.Equal(ExtensionPresence.Present, Running());
    }

    [Fact]
    public void AnEdgeThatNeverChecksInIsLockedAfterTheGrace()
    {
        Running();
        _clock.Advance(ExtensionLiveness.StartupGrace);

        Assert.Equal(ExtensionPresence.Missing, Running());
    }

    [Fact]
    public void AnExtensionThatGoesSilentIsMissing()
    {
        Running();
        _liveness.RecordBeat();
        Assert.Equal(ExtensionPresence.Present, Running());

        // Switched off: the check-ins stop.
        _clock.Advance(ExtensionLiveness.StaleAfter + TimeSpan.FromSeconds(1));

        Assert.Equal(ExtensionPresence.Missing, Running());
    }

    [Fact]
    public void RemovingTheExtensionLocksAtOnceAndStaysLockedAcrossARelaunch()
    {
        Running();
        _liveness.RecordBeat();

        _liveness.RecordRemoved();
        Assert.Equal(ExtensionPresence.Missing, Running());

        // Edge closed and reopened: no grace, because it is known to be gone.
        Assert.Equal(ExtensionPresence.Missing, _liveness.Evaluate(false, InstallProbeResult.Installed));
        Assert.Equal(ExtensionPresence.Missing, Running());

        // Reinstalled: the first check-in unlocks.
        _liveness.RecordBeat();
        Assert.Equal(ExtensionPresence.Present, Running());
    }

    [Fact]
    public void FakeCheckInsDoNotHideAnExtensionEdgeSaysIsGone()
    {
        Running();
        _liveness.RecordBeat();

        Assert.Equal(ExtensionPresence.Missing, Running(InstallProbeResult.NotInstalled));
    }

    [Fact]
    public void UnreadableSettingsLeaveTheDecisionToCheckIns()
    {
        Running(InstallProbeResult.Unknown);
        _liveness.RecordBeat();

        Assert.Equal(ExtensionPresence.Present, Running(InstallProbeResult.Unknown));
    }

    [Fact]
    public void WithEdgeClosedTheNormalPolicyStands()
    {
        Assert.Equal(ExtensionPresence.EdgeNotRunning, _liveness.Evaluate(false, InstallProbeResult.Installed));
        Assert.Equal(ExtensionPresence.EdgeNotRunning, _liveness.Evaluate(false, InstallProbeResult.Unknown));
    }

    [Fact]
    public void WithEdgeClosedAnUninstalledExtensionKeepsTheLock()
    {
        // So Edge opens on the extensions page, not unfiltered.
        Assert.Equal(ExtensionPresence.Missing, _liveness.Evaluate(false, InstallProbeResult.NotInstalled));
    }

    [Fact]
    public void EachLaunchGetsItsOwnGrace()
    {
        Running();
        _clock.Advance(TimeSpan.FromMinutes(5));
        _liveness.Evaluate(false, InstallProbeResult.Installed); // Closed.

        _clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(ExtensionPresence.Starting, Running()); // Reopened.
    }

    [Fact]
    public void ARebootDoesNotLeaveAStaleBaseline()
    {
        Running();
        _liveness.RecordBeat();

        _clock.Ticks = TimeSpan.FromMinutes(2).Ticks; // Monotonic clock restarted.

        Assert.Equal(ExtensionPresence.Starting, Running());
    }
}
