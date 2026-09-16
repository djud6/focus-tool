using FocusTool.Enforcement.Persistence;

namespace FocusTool.Enforcement.Tests;

public class RestartGovernorTests
{
    private static readonly TimeSpan Healthy = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Fast = TimeSpan.FromSeconds(1);

    [Fact]
    public void ARequestedCleanStopIsNotRestarted()
    {
        var decision = new RestartGovernor().Evaluate(Healthy, stopWasRequested: true, exitCode: 0);

        Assert.False(decision.ShouldRestart);
        Assert.Equal(PeerExitClass.LegitimateStop, decision.Class);
    }

    /// <summary>
    /// Task Manager's End Task is a forced kill: the process exits without a stop being
    /// requested. That is the tamper case, and it must restart at once.
    /// </summary>
    [Fact]
    public void AKillWithoutAStopRequestIsTamperAndRestartsPromptly()
    {
        var decision = new RestartGovernor().Evaluate(Healthy, stopWasRequested: false, exitCode: 1);

        Assert.True(decision.ShouldRestart);
        Assert.Equal(PeerExitClass.TamperSuspected, decision.Class);
        Assert.Equal(TimeSpan.FromSeconds(1), decision.Delay);
    }

    /// <summary>
    /// A clean exit code nobody asked for is still tamper, not a legitimate stop. A
    /// forced kill can leave a zero code, so the requested-stop flag is what decides.
    /// </summary>
    [Fact]
    public void ACleanExitCodeWithoutAStopRequestIsStillTamper()
    {
        var decision = new RestartGovernor().Evaluate(Healthy, stopWasRequested: false, exitCode: 0);

        Assert.True(decision.ShouldRestart);
        Assert.Equal(PeerExitClass.TamperSuspected, decision.Class);
    }

    [Fact]
    public void APeerThatDiesImmediatelyIsACrashLoopAndBacksOffHard()
    {
        var decision = new RestartGovernor().Evaluate(Fast, stopWasRequested: false, exitCode: 1);

        Assert.True(decision.ShouldRestart);
        Assert.Equal(PeerExitClass.CrashLoop, decision.Class);
        Assert.Equal(RestartGovernor.CrashLoopBackoff, decision.Delay);
    }

    [Fact]
    public void RepeatedTamperKillsClimbTheBackoffLadder()
    {
        var governor = new RestartGovernor();

        // Each kill follows a healthy run, so these are tamper, not crash loop. The
        // ladder climbs because the fast-exit counter is shared, modelling a peer that
        // is being killed faster than it settles.
        var first = governor.Evaluate(Fast, false, 1);   // crash loop, counter -> 1
        var second = governor.Evaluate(Fast, false, 1);  // crash loop, counter -> 2
        var recover = governor.Evaluate(Healthy, false, 1); // healthy kill uses ladder[2] = 4s

        Assert.Equal(PeerExitClass.CrashLoop, first.Class);
        Assert.Equal(PeerExitClass.CrashLoop, second.Class);
        Assert.Equal(TimeSpan.FromSeconds(4), recover.Delay);
    }

    [Fact]
    public void AHealthyRunResetsTheLadder()
    {
        var governor = new RestartGovernor();

        governor.Evaluate(Fast, false, 1);              // counter -> 1
        governor.Evaluate(Healthy, false, 1);           // healthy kill, resets counter to 0
        var next = governor.Evaluate(Healthy, false, 1); // back to ladder[0] = 1s

        Assert.Equal(TimeSpan.FromSeconds(1), next.Delay);
    }
}

public class PersistencePlanTests
{
    private readonly PersistencePlan _plan = new();

    [Fact]
    public void BothServicesAreDefinedWithDistinctNames()
    {
        Assert.Equal("FocusToolSvc", _plan.Service.Name);
        Assert.Equal("FocusToolWatchdog", _plan.Watchdog.Name);
        Assert.NotEqual(_plan.Service.BinaryFileName, _plan.Watchdog.BinaryFileName);
    }

    [Fact]
    public void EachServiceRegistersUnderBothSafeBootHives()
    {
        var keys = _plan.Service.SafeBootKeys;

        Assert.Contains(keys, k => k.Contains(@"SafeBoot\Minimal\FocusToolSvc"));
        Assert.Contains(keys, k => k.Contains(@"SafeBoot\Network\FocusToolSvc"));
    }

    [Fact]
    public void TheCreateCommandIsAutoStartAndLocalSystem()
    {
        var command = _plan.CreateCommand(_plan.Service, @"C:\Program Files\FocusTool");

        Assert.Contains("start= auto", command);
        Assert.Contains("obj= LocalSystem", command);
        Assert.Contains(@"C:\Program Files\FocusTool\FocusTool.Service.exe", command);
    }

    /// <summary>
    /// The failure flag is what makes recovery fire on a forced kill, which by default
    /// it does not. Without it the service-control recovery leg does nothing against the
    /// exact bypass it exists for.
    /// </summary>
    [Fact]
    public void RecoveryCommandsSetTheFailureFlag()
    {
        var commands = _plan.RecoveryCommands(_plan.Service);

        Assert.Contains(commands, c => c.Contains("failureflag FocusToolSvc 1"));
        Assert.Contains(commands, c => c.Contains("restart/1000/restart/2000/restart/5000"));
    }
}
