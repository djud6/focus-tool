using FocusTool.Contracts.Insight;
using FocusTool.Core.Rules;
using FocusTool.Enforcement;
using FocusTool.Enforcement.Browser;
using FocusTool.Time;

namespace FocusTool.Enforcement.Tests;

internal sealed class FakeRegistry : IPolicyRegistry
{
    private readonly Dictionary<string, Dictionary<string, PolicyValue>> _state = new(StringComparer.Ordinal);

    public int Writes { get; private set; }
    public bool ThrowOnWrite { get; set; }

    public IReadOnlyDictionary<string, PolicyValue> Read(ManagedBrowser browser) =>
        _state.TryGetValue(browser.Name, out var v) ? v : new Dictionary<string, PolicyValue>();

    public void Write(ManagedBrowser browser, IReadOnlyDictionary<string, PolicyValue> values)
    {
        if (ThrowOnWrite) throw new UnauthorizedAccessException("registry locked");
        Writes++;
        _state[browser.Name] = new Dictionary<string, PolicyValue>(values, StringComparer.Ordinal);
    }

    public void Corrupt(ManagedBrowser browser) => _state.Remove(browser.Name);

    public void Clear(ManagedBrowser browser, IEnumerable<string> names)
    {
        if (!_state.TryGetValue(browser.Name, out var values)) return;
        foreach (var name in names) values.Remove(name);
    }
}

internal sealed class FakeProcesses : IProcessController
{
    private readonly List<RunningProcess> _running;
    public List<int> Terminated { get; } = [];
    public bool ThrowOnList { get; set; }

    public FakeProcesses(params RunningProcess[] running) => _running = running.ToList();

    public IReadOnlyList<RunningProcess> List() =>
        ThrowOnList ? throw new InvalidOperationException("wmi unavailable") : _running.ToList();

    public bool Terminate(int pid)
    {
        Terminated.Add(pid);
        _running.RemoveAll(p => p.Pid == pid);
        return true;
    }
}

internal sealed class NameClassifier : IBrowserClassifier
{
    private readonly Dictionary<string, BrowserClass> _byName;
    public NameClassifier(Dictionary<string, BrowserClass> byName) => _byName = byName;

    public BrowserClass Classify(RunningProcess process) =>
        _byName.TryGetValue(process.Name, out var c) ? c : BrowserClass.NotABrowser;
}

internal sealed class CollectingSink : IInsightSink
{
    public List<InsightEvent> Events { get; } = [];

    public ValueTask RecordAsync(InsightEvent insightEvent, CancellationToken cancellationToken = default)
    {
        Events.Add(insightEvent);
        return ValueTask.CompletedTask;
    }
}

public class ReconcilerTests
{
    private static readonly DateTime WedNoon = new(2026, 9, 16, 12, 0, 0, DateTimeKind.Unspecified);
    private static readonly DateTimeOffset Trusted = new(2026, 9, 16, 11, 0, 0, TimeSpan.Zero);

    private static ExtensionLiveness NewLiveness() => new(new SteppingClock());

    /// <summary>
    /// A trusted schedule reading that lands on the given local time.
    /// </summary>
    /// <remarks>
    /// The reconciler takes an instant and converts it to local time itself, so the
    /// offset is attached here rather than assuming the test machine runs in UTC.
    /// Without this the scheduled-window assertions would pass or fail depending on
    /// where the build ran.
    /// </remarks>
    private static ScheduleReading Schedule(DateTime localNow, bool trusted = true) =>
        new(new DateTimeOffset(localNow, TimeZoneInfo.Local.GetUtcOffset(localNow)), trusted);

    private static readonly ScheduleReading WedNoonSchedule = Schedule(WedNoon);

    private static Rule Blocked(string pattern) => new("b", RuleKind.Website, pattern, RuleTier.Blocked);

    private static EnforcementReconciler Build(
        FakeRegistry registry,
        FakeProcesses processes,
        NameClassifier classifier,
        CollectingSink sink) =>
        new(registry, processes, classifier, sink, NewLiveness(), new FakeProbe());

    private static NameClassifier NoBrowsers() => new(new Dictionary<string, BrowserClass>());

    [Fact]
    public async Task TheFirstCycleWritesPolicyToEachManagedBrowser()
    {
        var registry = new FakeRegistry();
        var sink = new CollectingSink();
        var reconciler = Build(registry, new FakeProcesses(), NoBrowsers(), sink);

        var outcome = await reconciler.ReconcileAsync(new RuleSet([Blocked("youtube.com")]), WedNoonSchedule, Trusted);

        // Edge and Chrome written on the first pass, from nothing.
        Assert.Equal(ManagedBrowser.All.Count, outcome.BrowsersRepaired);
        Assert.Equal(ManagedBrowser.All.Count, registry.Writes);
    }

    [Fact]
    public async Task ASteadyStateCycleRewritesNothing()
    {
        var registry = new FakeRegistry();
        var reconciler = Build(registry, new FakeProcesses(), NoBrowsers(), new CollectingSink());
        var rules = new RuleSet([Blocked("youtube.com")]);

        await reconciler.ReconcileAsync(rules, WedNoonSchedule, Trusted);
        var writesAfterFirst = registry.Writes;

        var second = await reconciler.ReconcileAsync(rules, WedNoonSchedule, Trusted);

        Assert.Equal(0, second.BrowsersRepaired);
        Assert.Equal(writesAfterFirst, registry.Writes);
    }

    /// <summary>
    /// The core tamper-resistance property: a deleted policy key is simply rewritten
    /// on the next cycle, with no special detection path. Reasserting is the repair.
    /// </summary>
    [Fact]
    public async Task ADeletedPolicyKeyIsRewrittenNextCycle()
    {
        var registry = new FakeRegistry();
        var sink = new CollectingSink();
        var reconciler = Build(registry, new FakeProcesses(), NoBrowsers(), sink);
        var rules = new RuleSet([Blocked("youtube.com")]);

        await reconciler.ReconcileAsync(rules, WedNoonSchedule, Trusted);
        registry.Corrupt(ManagedBrowser.Edge);
        sink.Events.Clear();

        var outcome = await reconciler.ReconcileAsync(rules, WedNoonSchedule, Trusted);

        Assert.Equal(1, outcome.BrowsersRepaired);
        Assert.Contains(sink.Events, e => e.Kind == EnforcementInsightKinds.BrowserPolicyKeyAltered);
    }

    [Fact]
    public async Task ABlockedApplicationIsTerminated()
    {
        var processes = new FakeProcesses(
            new RunningProcess(100, "steam", @"C:\Games\steam.exe"),
            new RunningProcess(200, "notepad", @"C:\Windows\notepad.exe"));
        var sink = new CollectingSink();
        var reconciler = Build(new FakeRegistry(), processes, NoBrowsers(), sink);

        var rules = new RuleSet([new Rule("a", RuleKind.Application, "steam.exe", RuleTier.Blocked)]);
        var outcome = await reconciler.ReconcileAsync(rules, WedNoonSchedule, Trusted);

        Assert.Equal(1, outcome.ProcessesTerminated);
        Assert.Equal([100], processes.Terminated);
        Assert.Contains(sink.Events, e => e.Kind == EnforcementInsightKinds.BlockedApplicationTerminated);
    }

    [Fact]
    public async Task BlockedProcessMatchingIgnoresTheExeSuffixAndCase()
    {
        var processes = new FakeProcesses(new RunningProcess(1, "Steam", @"C:\steam.exe"));
        var reconciler = Build(new FakeRegistry(), processes, NoBrowsers(), new CollectingSink());

        // Rule says "steam.exe", process reports "Steam". Still a match.
        var rules = new RuleSet([new Rule("a", RuleKind.Application, "steam.exe", RuleTier.Blocked)]);
        await reconciler.ReconcileAsync(rules, WedNoonSchedule, Trusted);

        Assert.Equal([1], processes.Terminated);
    }

    [Fact]
    public async Task AnUnmanagedBrowserIsTerminated()
    {
        var processes = new FakeProcesses(
            new RunningProcess(1, "chrome", @"C:\Users\x\Downloads\chrome.exe"),
            new RunningProcess(2, "chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"));
        var classifier = new NameClassifier(new Dictionary<string, BrowserClass>()); // both classify NotABrowser by default
        var sink = new CollectingSink();

        // Make the classifier distinguish by path via a small custom impl.
        var pathClassifier = new PathClassifier(@"C:\Program Files\Google\Chrome\Application\chrome.exe");
        var reconciler = new EnforcementReconciler(new FakeRegistry(), processes, pathClassifier, sink, NewLiveness(), new FakeProbe());

        var outcome = await reconciler.ReconcileAsync(RuleSet.Empty, WedNoonSchedule, Trusted);

        Assert.Equal(1, outcome.UnmanagedBrowsersTerminated);
        Assert.Equal([1], processes.Terminated);
        Assert.Contains(sink.Events, e => e.Kind == EnforcementInsightKinds.UnmanagedBrowserTerminated);
    }

    [Fact]
    public async Task AManagedBrowserIsLeftAlone()
    {
        var processes = new FakeProcesses(
            new RunningProcess(2, "chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"));
        var reconciler = new EnforcementReconciler(
            new FakeRegistry(), processes,
            new PathClassifier(@"C:\Program Files\Google\Chrome\Application\chrome.exe"),
            new CollectingSink(), NewLiveness(), new FakeProbe());

        var outcome = await reconciler.ReconcileAsync(RuleSet.Empty, WedNoonSchedule, Trusted);

        Assert.Equal(0, outcome.UnmanagedBrowsersTerminated);
        Assert.Empty(processes.Terminated);
    }

    [Fact]
    public async Task EnforcementEventsAreNotRecordedWithAnUntrustedTimestamp()
    {
        var registry = new FakeRegistry();
        var sink = new CollectingSink();
        var reconciler = Build(registry, new FakeProcesses(), NoBrowsers(), sink);

        // No trusted instant, so schedules fall back to the machine clock. Restrictions
        // are still applied, but the only thing written is the fallback itself: an
        // enforcement event carrying a timestamp that could be wrong is worse than none.
        var outcome = await reconciler.ReconcileAsync(
            new RuleSet([Blocked("youtube.com")]), Schedule(WedNoon, trusted: false), trustedNow: null);

        Assert.Equal(ManagedBrowser.All.Count, outcome.BrowsersRepaired);
        Assert.Equal(
            [EnforcementInsightKinds.SystemClockUsedForSchedules],
            sink.Events.Select(e => e.Kind).ToArray());
    }

    [Fact]
    public async Task AScheduleOnTheMachineClockIsRecordedEveryCycle()
    {
        var sink = new CollectingSink();
        var reconciler = Build(new FakeRegistry(), new FakeProcesses(), NoBrowsers(), sink);
        var rules = new RuleSet([Blocked("youtube.com")]);

        await reconciler.ReconcileAsync(rules, Schedule(WedNoon, trusted: false), trustedNow: null);
        await reconciler.ReconcileAsync(rules, Schedule(WedNoon, trusted: false), trustedNow: null);

        // Every cycle, not just the first. The log is meant to show how long the
        // machine ran on its own clock, which a single entry would not.
        Assert.Equal(2, sink.Events.Count(e => e.Kind == EnforcementInsightKinds.SystemClockUsedForSchedules));
        Assert.All(sink.Events, e => Assert.Equal("system", e.Tags["timestampSource"]));
    }

    [Fact]
    public async Task ATrustedScheduleRecordsNoFallback()
    {
        var sink = new CollectingSink();
        var reconciler = Build(new FakeRegistry(), new FakeProcesses(), NoBrowsers(), sink);

        await reconciler.ReconcileAsync(new RuleSet([Blocked("youtube.com")]), WedNoonSchedule, Trusted);

        Assert.DoesNotContain(
            sink.Events, e => e.Kind == EnforcementInsightKinds.SystemClockUsedForSchedules);
    }

    [Fact]
    public async Task ALockedRegistryDoesNotStopTheProcessPass()
    {
        var registry = new FakeRegistry { ThrowOnWrite = true };
        var processes = new FakeProcesses(new RunningProcess(1, "steam", @"C:\steam.exe"));
        var reconciler = Build(registry, processes, NoBrowsers(), new CollectingSink());

        var rules = new RuleSet([new Rule("a", RuleKind.Application, "steam.exe", RuleTier.Blocked)]);

        // Registry write throws, but the blocked process is still terminated.
        var outcome = await reconciler.ReconcileAsync(rules, WedNoonSchedule, Trusted);

        Assert.Equal([1], processes.Terminated);
        Assert.Equal(1, outcome.ProcessesTerminated);
    }

    [Fact]
    public async Task AProcessListingFailureDoesNotThrow()
    {
        var processes = new FakeProcesses { ThrowOnList = true };
        var reconciler = Build(new FakeRegistry(), processes, NoBrowsers(), new CollectingSink());

        var outcome = await reconciler.ReconcileAsync(new RuleSet([Blocked("youtube.com")]), WedNoonSchedule, Trusted);

        // Browser pass still counted; process pass degraded to zero rather than crashing.
        Assert.Equal(ManagedBrowser.All.Count, outcome.BrowsersRepaired);
        Assert.Equal(0, outcome.ProcessesTerminated);
    }

    private sealed class PathClassifier : IBrowserClassifier
    {
        private readonly string _managedPath;
        public PathClassifier(string managedPath) => _managedPath = managedPath;

        public BrowserClass Classify(RunningProcess process)
        {
            if (process.Name is not ("chrome" or "msedge")) return BrowserClass.NotABrowser;

            return string.Equals(process.ExecutablePath, _managedPath, StringComparison.OrdinalIgnoreCase)
                ? BrowserClass.Managed
                : BrowserClass.Unmanaged;
        }
    }
}

internal sealed class FakeProbe : IExtensionInstallProbe
{
    public InstallProbeResult Result { get; set; } = InstallProbeResult.Installed;

    public InstallProbeResult Probe() => Result;
}
