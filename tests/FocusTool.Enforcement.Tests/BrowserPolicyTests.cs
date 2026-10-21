using FocusTool.Core.Rules;
using FocusTool.Enforcement.Browser;
using FocusTool.Time;

namespace FocusTool.Enforcement.Tests;

public class BrowserPolicyTests
{
    private static IReadOnlyDictionary<string, PolicyValue> Values(
        ExtensionPresence presence = ExtensionPresence.Present,
        string[]? permanent = null,
        string[]? blockedNow = null,
        bool safeSearch = false) =>
        BrowserPolicy.AllValues(new BrowserPolicyInput(presence, permanent ?? [], blockedNow ?? [], safeSearch));

    [Fact]
    public void EdgeAndChromeAreManaged()
    {
        Assert.Equal([ManagedBrowser.Edge, ManagedBrowser.Chrome], ManagedBrowser.All);
    }

    [Fact]
    public void ChromeGetsItsOwnNamesForTheSameLayers()
    {
        var values = BrowserPolicy.AllValues(
            ManagedBrowser.Chrome,
            new BrowserPolicyInput(ExtensionPresence.Missing, ["x.com"], [], PinSafeSearch: true));

        Assert.Equal(["chrome://extensions"], values[BrowserPolicy.UrlAllowlistValue].Items);
        Assert.Equal(["*"], values[BrowserPolicy.UrlBlocklistValue].Items);
        Assert.Equal(1, values[BrowserPolicy.IncognitoModeAvailabilityValue].DwordData);
        Assert.Equal(0, values[BrowserPolicy.AddPersonValue].DwordData);
        Assert.Equal(BrowserPolicy.FamilyDnsTemplate, values[BrowserPolicy.DnsOverHttpsTemplatesValue].StringData);

        // Edge's names, and Bing, which Chrome has no policy for, are not written.
        Assert.False(values.ContainsKey(BrowserPolicy.InPrivateModeAvailabilityValue));
        Assert.False(values.ContainsKey(BrowserPolicy.AddProfileValue));
        Assert.False(values.ContainsKey(BrowserPolicy.ForceBingSafeSearchValue));
    }

    [Fact]
    public void AnOlderExtensionThatNamesNoBrowserIsEdge()
    {
        Assert.Equal(ManagedBrowser.Edge, ManagedBrowser.FromKey(null));
        Assert.Equal(ManagedBrowser.Chrome, ManagedBrowser.FromKey("chrome"));
    }

    [Fact]
    public void WithoutTheExtensionEdgeCanOnlyOpenTheExtensionsPage()
    {
        var values = Values(ExtensionPresence.Missing, permanent: ["x.com"], blockedNow: ["youtube.com"]);

        Assert.Equal(["*"], values[BrowserPolicy.UrlBlocklistValue].Items);
        Assert.Equal([BrowserPolicy.ExtensionsPage], values[BrowserPolicy.UrlAllowlistValue].Items);
    }

    [Theory]
    [InlineData(ExtensionPresence.Present)]
    [InlineData(ExtensionPresence.Starting)]
    [InlineData(ExtensionPresence.EdgeNotRunning)]
    public void WithTheExtensionTheOrdinaryBlocklistApplies(ExtensionPresence presence)
    {
        var values = Values(presence, permanent: ["x.com"], blockedNow: ["youtube.com"]);

        Assert.Equal(["x.com", "youtube.com"], values[BrowserPolicy.UrlBlocklistValue].Items);
        // Written empty rather than omitted, so leaving the lockdown clears the exception.
        Assert.True(values[BrowserPolicy.UrlAllowlistValue].IsList);
        Assert.Empty(values[BrowserPolicy.UrlAllowlistValue].Items);
    }

    [Fact]
    public void TheBrowserBlocksThePermanentTierAndEverythingBlockedNow()
    {
        var items = Values(
            permanent: ["twitter.com", "https://X.com/", "*.adult.example"],
            blockedNow: ["youtube.com", "x.com", "reddit.com/r/all"])[BrowserPolicy.UrlBlocklistValue].Items;

        // Permanent first, sorted; then the rest, sorted, without repeating x.com.
        // Paths are kept, so a path rule blocks that path and not the whole site.
        Assert.Equal(["adult.example", "twitter.com", "x.com", "reddit.com/r/all", "youtube.com"], items);
    }

    [Fact]
    public void WhenTheCapBitesThePermanentTierIsKept()
    {
        var permanent = Enumerable.Range(0, 10).Select(i => $"permanent{i}.example").ToArray();
        var scheduled = Enumerable.Range(0, 1500).Select(i => $"site{i:D4}.example").ToArray();

        var items = BrowserPolicy.UrlBlocklist(permanent, scheduled);

        Assert.Equal(BrowserPolicy.UrlBlocklistLimit, items.Count);
        Assert.All(permanent, p => Assert.Contains(p, items));
    }

    [Fact]
    public void AdultDomainsAreRefusedAtLookupThroughTheFamilyResolver()
    {
        var values = Values();

        Assert.Equal("secure", values[BrowserPolicy.DnsOverHttpsModeValue].StringData);
        Assert.Equal(BrowserPolicy.FamilyDnsTemplate, values[BrowserPolicy.DnsOverHttpsTemplatesValue].StringData);
    }

    [Fact]
    public void EveryWayToABrowserWithoutTheExtensionIsOff()
    {
        var values = Values();

        Assert.Equal(1, values[BrowserPolicy.InPrivateModeAvailabilityValue].DwordData);
        Assert.Equal(0, values[BrowserPolicy.GuestModeValue].DwordData);
        Assert.Equal(0, values[BrowserPolicy.AddProfileValue].DwordData);
    }

    [Theory]
    [InlineData(true, 1, 2, 1)]
    [InlineData(false, 0, 0, 0)]
    public void SafeSearchFollowsTheWindow(bool pinned, int google, int bing, int youtube)
    {
        var values = Values(safeSearch: pinned);

        Assert.Equal(google, values[BrowserPolicy.ForceGoogleSafeSearchValue].DwordData);
        Assert.Equal(bing, values[BrowserPolicy.ForceBingSafeSearchValue].DwordData);
        Assert.Equal(youtube, values[BrowserPolicy.ForceYouTubeRestrictValue].DwordData);
    }

    [Fact]
    public void ListsWithTheSameEntriesAreEqual()
    {
        Assert.Equal(PolicyValue.List(["a.com", "b.com"]), PolicyValue.List(new List<string> { "a.com", "b.com" }));
        Assert.NotEqual(PolicyValue.List(["a.com", "b.com"]), PolicyValue.List(["a.com"]));
    }

    // ---- Through the reconciler ------------------------------------------------

    private sealed class Rig
    {
        public FakeRegistry Registry { get; } = new();
        public SteppingClock Clock { get; } = new();
        public FakeProbe Probe { get; } = new();
        public CollectingSink Sink { get; } = new();
        public ExtensionLiveness Liveness { get; }
        public FakeProcesses Processes { get; }
        public EnforcementReconciler Reconciler { get; }

        public Rig(bool edgeRunning = true)
        {
            Liveness = new ExtensionLiveness(Clock);
            Processes = edgeRunning
                ? new FakeProcesses(new RunningProcess(7, "msedge", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"))
                : new FakeProcesses();
            Reconciler = new EnforcementReconciler(
                Registry, Processes, new NameClassifier(new() { ["msedge"] = BrowserClass.Managed }), Sink, Liveness, Probe);
        }

        public async Task<ReconcileOutcome> CycleAsync(RuleSet? rules = null) =>
            await Reconciler.ReconcileAsync(
                rules ?? new RuleSet([new Rule("b", RuleKind.Website, "youtube.com", RuleTier.Blocked)]),
                new ScheduleReading(DateTimeOffset.UtcNow, FromTrustedSource: true),
                DateTimeOffset.UtcNow);

        public IReadOnlyList<string> Blocklist => Registry.Read(ManagedBrowser.Edge)[BrowserPolicy.UrlBlocklistValue].Items;
    }

    [Fact]
    public async Task ASiteBlockedByARuleReachesEdgesOwnBlocklist()
    {
        var rig = new Rig();
        rig.Liveness.RecordBeat();

        await rig.CycleAsync();

        Assert.Contains("youtube.com", rig.Blocklist);
    }

    [Fact]
    public async Task SwitchingTheExtensionOffLocksEdgeDownAndBackOnReleasesIt()
    {
        var rig = new Rig();
        rig.Liveness.RecordBeat();
        await rig.CycleAsync();

        rig.Clock.Advance(ExtensionLiveness.StaleAfter + TimeSpan.FromSeconds(1));
        var locked = await rig.CycleAsync();

        Assert.Equal(ExtensionPresence.Missing, locked.ExtensionPresence);
        Assert.Equal(["*"], rig.Blocklist);
        Assert.Contains(rig.Sink.Events, e => e.Kind == EnforcementInsightKinds.ExtensionHeartbeatLost);

        rig.Liveness.RecordBeat();
        var released = await rig.CycleAsync();

        Assert.Equal(ExtensionPresence.Present, released.ExtensionPresence);
        Assert.Equal(["youtube.com"], rig.Blocklist);
    }

    [Fact]
    public async Task FakeCheckInsWithTheExtensionRemovedStillLockEdge()
    {
        var rig = new Rig();
        rig.Liveness.RecordBeat();
        rig.Probe.Result = InstallProbeResult.NotInstalled;

        var outcome = await rig.CycleAsync();

        Assert.Equal(ExtensionPresence.Missing, outcome.ExtensionPresence);
        Assert.Equal(["*"], rig.Blocklist);
    }

    [Fact]
    public async Task TheLockIsRecordedOnceNotEveryCycle()
    {
        var rig = new Rig();
        rig.Liveness.RecordRemoved();

        await rig.CycleAsync();
        await rig.CycleAsync();
        await rig.CycleAsync();

        Assert.Single(rig.Sink.Events, e => e.Kind == EnforcementInsightKinds.ExtensionHeartbeatLost);
    }

    [Fact]
    public async Task ASteadyStateDoesNotCauseARewriteEveryCycle()
    {
        var rig = new Rig();
        rig.Liveness.RecordBeat();

        await rig.CycleAsync();
        var second = await rig.CycleAsync();

        // Includes the empty allowlist, which is stored as no key at all.
        Assert.Equal(0, second.BrowsersRepaired);
    }

    [Fact]
    public async Task AnEmptyBlocklistIsAlsoASteadyState()
    {
        var rig = new Rig();
        rig.Liveness.RecordBeat();

        await rig.CycleAsync(RuleSet.Empty);
        var second = await rig.CycleAsync(RuleSet.Empty);

        Assert.Equal(0, second.BrowsersRepaired);
    }
}
