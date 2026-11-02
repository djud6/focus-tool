using FocusTool.Enforcement.Browser;

namespace FocusTool.Enforcement.Tests;

/// <summary>Force-installing the published extension from the browser's own store.</summary>
public class StoreInstallTests
{
    private static readonly ManagedBrowser PublishedEdge = ManagedBrowser.Edge with { StoreExtensionId = "storeid" };

    private static IReadOnlyDictionary<string, PolicyValue> Values(ManagedBrowser browser, IReadOnlyList<string>? forcelist = null) =>
        BrowserPolicy.AllValues(browser, new BrowserPolicyInput(ExtensionPresence.Present, [], [], false, forcelist));

    /// <summary>Writes by name, as the real registry does, rather than replacing everything.</summary>
    private sealed class MergingRegistry : IPolicyRegistry
    {
        public Dictionary<string, PolicyValue> Values { get; } = new(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, PolicyValue> Read(ManagedBrowser browser) => Values;

        public void Write(ManagedBrowser browser, IReadOnlyDictionary<string, PolicyValue> values)
        {
            foreach (var (name, value) in values)
            {
                if (value.IsList && value.Items.Count == 0) Values.Remove(name);
                else Values[name] = value;
            }
        }

        public void Clear(ManagedBrowser browser, IEnumerable<string> names)
        {
            foreach (var name in names) Values.Remove(name);
        }
    }

    [Fact]
    public void UnpublishedLeavesTheForcelistAlone()
    {
        Assert.Null(ManagedBrowser.Edge.StoreExtensionId);
        Assert.False(Values(ManagedBrowser.Edge, ["other;https://x"]).ContainsKey(BrowserPolicy.ExtensionInstallForcelistValue));
    }

    [Fact]
    public void PublishedIsForceInstalledFromTheBrowsersOwnStore()
    {
        var edge = Values(PublishedEdge)[BrowserPolicy.ExtensionInstallForcelistValue].Items;
        Assert.Equal(["storeid;https://edge.microsoft.com/extensionwebstorebase/v1/crx"], edge);

        var chrome = BrowserPolicy.Forcelist(ManagedBrowser.Chrome with { StoreExtensionId = "cws" }, null);
        Assert.Equal(["cws;https://clients2.google.com/service/update2/crx"], chrome);
    }

    [Fact]
    public void OtherSoftwaresEntriesAreKeptAndOursIsNotDoubled()
    {
        var list = Values(PublishedEdge, ["antivirus;https://av", "STOREID;https://stale"])
            [BrowserPolicy.ExtensionInstallForcelistValue].Items;

        Assert.Equal(["antivirus;https://av", "storeid;https://edge.microsoft.com/extensionwebstorebase/v1/crx"], list);
    }

    [Fact]
    public void ASteadyForcelistIsWrittenTheSameEachTime()
    {
        var first = Values(PublishedEdge, ["antivirus"])[BrowserPolicy.ExtensionInstallForcelistValue];
        var second = Values(PublishedEdge, first.Items)[BrowserPolicy.ExtensionInstallForcelistValue];

        Assert.Equal(first, second);
    }

    [Fact]
    public void TheForcelistIsNeverClearedWhole()
    {
        Assert.DoesNotContain(BrowserPolicy.ExtensionInstallForcelistValue, BrowserPolicy.ManagedValueNames);
    }

    [Fact]
    public void ReleasingTakesOnlyOurEntryOff()
    {
        var registry = new MergingRegistry();
        registry.Write(PublishedEdge, Values(PublishedEdge, ["antivirus;https://av"]));

        PolicyRelease.Release(registry, PublishedEdge, ["storeid"]);

        Assert.Equal(["antivirus;https://av"], registry.Values[BrowserPolicy.ExtensionInstallForcelistValue].Items);
        Assert.False(registry.Values.ContainsKey(BrowserPolicy.UrlBlocklistValue));
    }

    [Fact]
    public void ReleasingWhenOursWasTheOnlyEntryLeavesNoList()
    {
        var registry = new MergingRegistry();
        registry.Write(PublishedEdge, Values(PublishedEdge));

        PolicyRelease.Release(registry, PublishedEdge, ["storeid"]);

        Assert.Empty(registry.Values);
    }

    [Fact]
    public void SwitchingOffKeepsTheExtension()
    {
        var registry = new MergingRegistry();
        registry.Write(PublishedEdge, Values(PublishedEdge));

        PolicyRelease.Release(registry, PublishedEdge, releaseExtension: false);

        Assert.Single(registry.Values);
        Assert.True(registry.Values.ContainsKey(BrowserPolicy.ExtensionInstallForcelistValue));
    }

    [Fact]
    public void InstalledUnderAnyOfItsIdsCountsAsInstalled()
    {
        const string prefs = """{"extensions":{"settings":{"storeid":{"path":"storeid\\1.0_0","state":1}}}}""";

        Assert.Equal(InstallProbeResult.Installed,
            EdgeProfileSettings.ExtensionState(prefs, null, [ExtensionIdentity.UnpackedId, "storeid"]));
        Assert.Equal(InstallProbeResult.NotInstalled,
            EdgeProfileSettings.ExtensionState(prefs, null, [ExtensionIdentity.UnpackedId]));
        Assert.Equal(InstallProbeResult.Unknown,
            EdgeProfileSettings.ExtensionState(null, null, [ExtensionIdentity.UnpackedId, "storeid"]));
    }
}
