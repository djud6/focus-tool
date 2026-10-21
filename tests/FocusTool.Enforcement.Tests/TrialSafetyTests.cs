using FocusTool.Core.Rules;
using FocusTool.Enforcement.Browser;
using FocusTool.Time;

namespace FocusTool.Enforcement.Tests;

/// <summary>
/// The safeguards that make a trial on a machine in daily use reversible: a dry
/// run that touches nothing, and taking the policy back off.
/// </summary>
public class TrialSafetyTests
{
    private static readonly RuleSet Rules = new([
        new Rule("b", RuleKind.Website, "youtube.com", RuleTier.Blocked),
        new Rule("a", RuleKind.Application, "steam.exe", RuleTier.Blocked)
    ]);

    private readonly FakeRegistry _registry = new();
    private readonly FakeProcesses _processes = new(
        new RunningProcess(1, "steam", @"C:\Games\steam.exe"),
        new RunningProcess(2, "chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"));
    private readonly CollectingSink _sink = new();
    private readonly EnforcementReconciler _reconciler;

    public TrialSafetyTests()
    {
        var clock = new SteppingClock();
        var liveness = new ExtensionLiveness(clock);
        liveness.RecordBeat();

        _reconciler = new EnforcementReconciler(
            _registry,
            _processes,
            new NameClassifier(new() { ["chrome"] = BrowserClass.Unmanaged }),
            _sink,
            liveness,
            new FakeProbe());
    }

    private Task<ReconcileOutcome> CycleAsync(EnforcementBehaviour behaviour) =>
        _reconciler.ReconcileAsync(
            Rules,
            new ScheduleReading(DateTimeOffset.UtcNow, FromTrustedSource: true),
            DateTimeOffset.UtcNow,
            CancellationToken.None,
            behaviour);

    [Fact]
    public async Task ADryRunReportsEverythingAndChangesNothing()
    {
        var outcome = await CycleAsync(EnforcementBehaviour.DryRun);

        // Same counts as a real cycle would report.
        Assert.Equal(ManagedBrowser.All.Count, outcome.BrowsersRepaired);
        Assert.Equal(1, outcome.ProcessesTerminated);
        Assert.Equal(1, outcome.UnmanagedBrowsersTerminated);
        Assert.Contains("youtube.com", outcome.Plan.BlockedWebsites);

        // And nothing happened.
        Assert.Equal(0, _registry.Writes);
        Assert.Empty(_processes.Terminated);
        Assert.Empty(_sink.Events);
    }

    [Fact]
    public async Task ADryRunStaysADryRunAcrossCycles()
    {
        await CycleAsync(EnforcementBehaviour.DryRun);
        var second = await CycleAsync(EnforcementBehaviour.DryRun);

        // It keeps reporting the difference, because it never closed it.
        Assert.Equal(ManagedBrowser.All.Count, second.BrowsersRepaired);
        Assert.Equal(0, _registry.Writes);
    }

    [Fact]
    public async Task BlockingWithoutClosingAnythingIsPossible()
    {
        // The trial setting for a machine in daily use: Edge gets the policy, but no
        // browser or application is closed, so no open work is lost.
        var outcome = await CycleAsync(new EnforcementBehaviour(WritePolicy: true, TerminateProcesses: false));

        Assert.Equal(ManagedBrowser.All.Count, _registry.Writes);
        Assert.Contains("youtube.com", _registry.Read(ManagedBrowser.Edge)[BrowserPolicy.UrlBlocklistValue].Items);
        Assert.Empty(_processes.Terminated);
    }

    [Fact]
    public async Task StoppingTakesBackEveryValueItWroteAndNothingElse()
    {
        await CycleAsync(EnforcementBehaviour.Enforce);
        _registry.Write(ManagedBrowser.Edge, new Dictionary<string, PolicyValue>
        {
            ["HomepageLocation"] = PolicyValue.String("https://example.com") // Someone else's policy.
        });

        _registry.Clear(ManagedBrowser.Edge, BrowserPolicy.ManagedValueNames);

        var left = _registry.Read(ManagedBrowser.Edge);
        Assert.Equal(["HomepageLocation"], left.Keys);
    }

    [Fact]
    public async Task ATrialNeedNotLockTheBrowserBeforeTheExtensionIsEverLoaded()
    {
        var clock = new SteppingClock();
        var liveness = new ExtensionLiveness(clock); // No check-ins ever.
        var reconciler = new EnforcementReconciler(
            _registry, new FakeProcesses(), new NameClassifier([]), _sink, liveness,
            new FakeProbe { Result = InstallProbeResult.NotInstalled });

        var outcome = await reconciler.ReconcileAsync(
            Rules,
            new ScheduleReading(DateTimeOffset.UtcNow, FromTrustedSource: true),
            DateTimeOffset.UtcNow,
            CancellationToken.None,
            new EnforcementBehaviour(LockBrowserWithoutExtension: false));

        // Reported honestly, but the browser keeps working with the ordinary blocks.
        Assert.Equal(ExtensionPresence.Missing, outcome.ExtensionPresence);
        Assert.Equal(["youtube.com"], _registry.Read(ManagedBrowser.Edge)[BrowserPolicy.UrlBlocklistValue].Items);
    }

    [Fact]
    public void TheListOfValuesToTakeBackCoversEveryValueWritten()
    {
        // If a new policy value is added without adding it here, stopping the trial
        // would leave it behind on the machine.
        var written = ManagedBrowser.All
            .SelectMany(browser => BrowserPolicy.AllValues(
                browser,
                new BrowserPolicyInput(ExtensionPresence.Present, ["x.com"], ["youtube.com"], PinSafeSearch: true)).Keys)
            .Distinct();

        Assert.Equal(written.Order(), BrowserPolicy.ManagedValueNames.Order());
    }

    [Fact]
    public void TheLockdownValuesAreAlsoCovered()
    {
        var written = BrowserPolicy.AllValues(
            new BrowserPolicyInput(ExtensionPresence.Missing, [], [], PinSafeSearch: false)).Keys;

        Assert.All(written, name => Assert.Contains(name, BrowserPolicy.ManagedValueNames));
    }
}
