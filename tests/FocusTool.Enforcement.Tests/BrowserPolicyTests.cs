using System.Text.Json;
using FocusTool.Core.Rules;
using FocusTool.Enforcement.Browser;

namespace FocusTool.Enforcement.Tests;

public class BrowserPolicyTests
{
    private const string Feed = "http://127.0.0.1:47810/ext/updates.xml";

    [Fact]
    public void TheExtensionIsForceInstalledFromTheLocalFeed()
    {
        using var json = JsonDocument.Parse(BrowserPolicy.ExtensionSettings(ManagedBrowser.Chrome, Feed));
        var ours = json.RootElement.GetProperty(ManagedBrowser.Chrome.ExtensionId);

        Assert.Equal("force_installed", ours.GetProperty("installation_mode").GetString());
        Assert.Equal(Feed, ours.GetProperty("update_url").GetString());
    }

    [Fact]
    public void TheExtensionIsNeverBarredFromAnyHost()
    {
        // runtime_blocked_hosts stops the extension acting on a host. Putting the
        // permanent hosts there disabled the extension's blocking of exactly those
        // sites. This test exists so that mistake cannot come back.
        var values = BrowserPolicy.AllValues(ManagedBrowser.Chrome, Feed, ["x.com", "adult.example"], false);

        Assert.DoesNotContain("runtime_blocked_hosts", values[BrowserPolicy.ExtensionSettingsValue].StringData);
    }

    [Fact]
    public void PermanentHostsAreBlockedByTheBrowserItself()
    {
        var values = BrowserPolicy.AllValues(
            ManagedBrowser.Edge, Feed, ["twitter.com", "https://X.com/home", "*.adult.example"], false);

        var list = values[BrowserPolicy.UrlBlocklistValue];

        Assert.True(list.IsList);
        // Bare hosts, which block every subdomain too; sorted, lower-cased, no paths.
        Assert.Equal(["adult.example", "twitter.com", "x.com"], list.Items);
    }

    [Fact]
    public void TheBlocklistIsWrittenEvenWhenEmpty()
    {
        // An empty list is still an active value, so a host removed from the tier by a
        // future list change does not linger in the registry from an earlier write.
        var values = BrowserPolicy.AllValues(ManagedBrowser.Chrome, Feed, [], false);

        Assert.True(values[BrowserPolicy.UrlBlocklistValue].IsList);
        Assert.Empty(values[BrowserPolicy.UrlBlocklistValue].Items);
    }

    [Fact]
    public void TheBlocklistStaysWithinWhatTheBrowserAccepts()
    {
        var many = Enumerable.Range(0, 1500).Select(i => $"site{i:D4}.example");

        var items = BrowserPolicy.UrlBlocklist(many);

        Assert.Equal(BrowserPolicy.UrlBlocklistLimit, items.Count);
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
    public async Task APermanentRuleDoesNotCauseARewriteEveryCycle()
    {
        var registry = new FakeRegistry();
        var sink = new CollectingSink();
        var reconciler = new EnforcementReconciler(
            registry, new FakeProcesses(), new NameClassifier(new Dictionary<string, BrowserClass>()), sink, Feed);

        var rules = new RuleSet([new Rule("p", RuleKind.Website, "x.com", RuleTier.Permanent)]);
        var schedule = new FocusTool.Time.ScheduleReading(DateTimeOffset.UtcNow, FromTrustedSource: true);

        await reconciler.ReconcileAsync(rules, schedule, DateTimeOffset.UtcNow);
        var second = await reconciler.ReconcileAsync(rules, schedule, DateTimeOffset.UtcNow);

        Assert.Equal(0, second.BrowsersRepaired);
    }
}
