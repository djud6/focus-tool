using System.Text.Json;
using FocusTool.Core.Rules;
using FocusTool.Enforcement.Browser;

namespace FocusTool.Enforcement.Tests;

public class BrowserPolicyTests
{
    private const string ExtensionId = "abcdefghijklmnopabcdefghijklmnop";

    private static IReadOnlyDictionary<string, PolicyValue> Values(
        string? extensionId = ExtensionId,
        string[]? permanent = null,
        string[]? blockedNow = null,
        bool safeSearch = false) =>
        BrowserPolicy.AllValues(new BrowserPolicyInput(extensionId, permanent ?? [], blockedNow ?? [], safeSearch));

    [Fact]
    public void OnlyEdgeIsManaged()
    {
        // Chrome cannot have the locked extension on a personal PC without a paid
        // Web Store listing, so it is terminated rather than managed.
        Assert.Equal([ManagedBrowser.Edge], ManagedBrowser.All);
    }

    [Fact]
    public void TheExtensionIsForceInstalledFromEdgeAddOns()
    {
        using var json = JsonDocument.Parse(Values()[BrowserPolicy.ExtensionSettingsValue].StringData!);
        var ours = json.RootElement.GetProperty(ExtensionId);

        Assert.Equal("force_installed", ours.GetProperty("installation_mode").GetString());
        Assert.Equal(BrowserPolicy.EdgeAddOnsUpdateUrl, ours.GetProperty("update_url").GetString());
    }

    [Fact]
    public void BeforeTheExtensionIsPublishedEveryOtherLayerStillApplies()
    {
        var values = Values(extensionId: null, permanent: ["x.com"]);

        using var json = JsonDocument.Parse(values[BrowserPolicy.ExtensionSettingsValue].StringData!);
        Assert.Single(json.RootElement.EnumerateObject()); // Only the "*" default.

        Assert.Equal(["x.com"], values[BrowserPolicy.UrlBlocklistValue].Items);
        Assert.Equal("secure", values[BrowserPolicy.DnsOverHttpsModeValue].StringData);
        Assert.Equal(1, values[BrowserPolicy.InPrivateModeAvailabilityValue].DwordData);
    }

    [Theory]
    [InlineData("aaaa")]
    [InlineData("ABCDEFGHIJKLMNOPABCDEFGHIJKLMNOP")]
    [InlineData("abcdefghijklmnopabcdefghijklmnoq")] // q is outside a to p
    public void AMalformedExtensionIdIsRefusedAtStartup(string id)
    {
        Assert.False(BrowserPolicy.IsValidExtensionId(id));
        Assert.Throws<ArgumentException>(() => new EnforcementReconciler(
            new FakeRegistry(), new FakeProcesses(), new NameClassifier([]), new CollectingSink(), id));
    }

    [Fact]
    public void TheExtensionIsNeverBarredFromAnyHost()
    {
        // runtime_blocked_hosts stops the extension acting on a host. Putting the
        // permanent hosts there disabled the extension's blocking of exactly those
        // sites. This test exists so that mistake cannot come back.
        Assert.DoesNotContain(
            "runtime_blocked_hosts",
            Values(permanent: ["x.com"])[BrowserPolicy.ExtensionSettingsValue].StringData);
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
    public void TheBlocklistIsWrittenEvenWhenEmpty()
    {
        // An empty list is still an active value, so a site whose window opened does
        // not linger in the registry from the write made while it was closed.
        var list = Values()[BrowserPolicy.UrlBlocklistValue];

        Assert.True(list.IsList);
        Assert.Empty(list.Items);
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
    public void PrivateWindowsAndGuestModeAreOff()
    {
        // Extensions do not run in InPrivate by default, so a private window would be
        // a way around the extension.
        var values = Values();

        Assert.Equal(1, values[BrowserPolicy.InPrivateModeAvailabilityValue].DwordData);
        Assert.Equal(0, values[BrowserPolicy.GuestModeValue].DwordData);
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
        // The reconciler compares values to decide whether to rewrite. A list that
        // compared by reference would be rewritten, and logged as tampering, every cycle.
        Assert.Equal(PolicyValue.List(["a.com", "b.com"]), PolicyValue.List(new List<string> { "a.com", "b.com" }));
        Assert.NotEqual(PolicyValue.List(["a.com", "b.com"]), PolicyValue.List(["a.com"]));
    }

    [Fact]
    public async Task ASteadyStateDoesNotCauseARewriteEveryCycle()
    {
        var registry = new FakeRegistry();
        var reconciler = new EnforcementReconciler(
            registry, new FakeProcesses(), new NameClassifier([]), new CollectingSink(), ExtensionId);

        var rules = new RuleSet([
            new Rule("p", RuleKind.Website, "x.com", RuleTier.Permanent),
            new Rule("b", RuleKind.Website, "youtube.com", RuleTier.Blocked)
        ]);
        var schedule = new FocusTool.Time.ScheduleReading(DateTimeOffset.UtcNow, FromTrustedSource: true);

        await reconciler.ReconcileAsync(rules, schedule, DateTimeOffset.UtcNow);
        var second = await reconciler.ReconcileAsync(rules, schedule, DateTimeOffset.UtcNow);

        Assert.Equal(0, second.BrowsersRepaired);
    }

    [Fact]
    public async Task ASiteBlockedByARuleReachesTheBrowsersOwnBlocklist()
    {
        var registry = new FakeRegistry();
        var reconciler = new EnforcementReconciler(
            registry, new FakeProcesses(), new NameClassifier([]), new CollectingSink(), ExtensionId);

        var rules = new RuleSet([new Rule("b", RuleKind.Website, "youtube.com", RuleTier.Blocked)]);
        var schedule = new FocusTool.Time.ScheduleReading(DateTimeOffset.UtcNow, FromTrustedSource: true);

        await reconciler.ReconcileAsync(rules, schedule, DateTimeOffset.UtcNow);

        Assert.Contains("youtube.com", registry.Read(ManagedBrowser.Edge)[BrowserPolicy.UrlBlocklistValue].Items);
    }
}
