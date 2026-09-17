using System.Text.Json;
using System.Text.Json.Nodes;

namespace FocusTool.Enforcement.Browser;

/// <summary>A Chromium browser the tool manages.</summary>
/// <remarks>
/// Chrome and Edge only, by decision. Both read the same policy schema from their
/// own registry root, so managing the pair costs one extra root over managing one.
/// Firefox was dropped because release builds refuse an unsigned extension under any
/// policy, and every other browser is terminated rather than managed.
/// </remarks>
public sealed record ManagedBrowser(string Name, string PolicyRoot, string ExtensionId)
{
    public static ManagedBrowser Chrome { get; } = new(
        "Chrome",
        @"SOFTWARE\Policies\Google\Chrome",
        // Placeholder id. Set for real from the packed extension's key during the
        // extension spike; the id is the first 128 bits of the key's SHA-256.
        "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");

    public static ManagedBrowser Edge { get; } = new(
        "Edge",
        @"SOFTWARE\Policies\Microsoft\Edge",
        "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");

    public static IReadOnlyList<ManagedBrowser> All { get; } = [Chrome, Edge];
}

/// <summary>
/// Builds the policy values written to a browser's registry root.
/// </summary>
/// <remarks>
/// Pure string generation, so the exact bytes headed for the registry can be
/// asserted on any machine. The registry write itself is a thin adapter that only
/// the VM exercises.
///
/// The load-bearing value is <c>ExtensionSettings</c>: one JSON blob that
/// force-installs the extension and, critically, greys out its Remove and Disable
/// controls. There is nothing for the user to click, so the "just turn it off"
/// failure mode never arises.
///
/// The permanent hosts are backstopped by <c>URLBlocklist</c>, which the browser
/// enforces itself, so they stay blocked even if the extension is not running.
/// This previously used the extension's <c>runtime_blocked_hosts</c>, which reads
/// like a blocklist but is the opposite: it stops the extension from acting on
/// those hosts, so it would have disabled the extension's own blocking of exactly
/// the sites it was meant to back up.
/// </remarks>
public static class BrowserPolicy
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    /// <summary>The name of the one policy value that force-installs and locks the extension.</summary>
    public const string ExtensionSettingsValue = "ExtensionSettings";

    /// <summary>The browser's own URL blocklist, a list policy stored as a numbered subkey.</summary>
    public const string UrlBlocklistValue = "URLBlocklist";

    /// <summary>
    /// The most entries the browsers accept in <c>URLBlocklist</c>. Beyond this the
    /// policy is ignored, so the list is capped rather than risking the whole backstop.
    /// </summary>
    public const int UrlBlocklistLimit = 1000;

    /// <summary>The name of the value that forces Google safe search at the browser level.</summary>
    public const string ForceGoogleSafeSearchValue = "ForceGoogleSafeSearch";

    /// <summary>The name of the value that forces safe search on Bing.</summary>
    public const string ForceBingSafeSearchValue = "ForceSafeSearch";

    /// <summary>
    /// The <c>ExtensionSettings</c> JSON for a browser.
    /// </summary>
    /// <param name="updateManifestUrl">
    /// Where the browser fetches the extension package. Served by the local API on
    /// loopback, so a missing extension directory is reinstalled from this machine
    /// without the network.
    /// </param>
    public static string ExtensionSettings(ManagedBrowser browser, string updateManifestUrl)
    {
        ArgumentNullException.ThrowIfNull(browser);
        ArgumentException.ThrowIfNullOrWhiteSpace(updateManifestUrl);

        var forced = new JsonObject
        {
            ["installation_mode"] = "force_installed",
            ["update_url"] = updateManifestUrl,
            ["toolbar_pin"] = "force_pinned"
        };

        var settings = new JsonObject
        {
            // Default every other extension to allowed, so this policy locks our
            // extension without turning the browser into a locked-down appliance.
            ["*"] = new JsonObject { ["installation_mode"] = "allowed" },
            [browser.ExtensionId] = forced
        };

        return settings.ToJsonString(Options);
    }

    /// <summary>
    /// Every policy value for a browser, as name/data pairs ready to write.
    /// </summary>
    /// <param name="pinGoogleSafeSearch">
    /// Whether any active rule asks for safe search. Browser-level safe search is
    /// all-or-nothing per engine, so it is on whenever at least one site wants it
    /// and its window is open, and off otherwise. Per-site precision is the
    /// extension's job; this is the coarse backstop.
    /// </param>
    public static IReadOnlyDictionary<string, PolicyValue> AllValues(
        ManagedBrowser browser,
        string updateManifestUrl,
        IEnumerable<string> permanentHosts,
        bool pinGoogleSafeSearch)
    {
        var values = new Dictionary<string, PolicyValue>(StringComparer.Ordinal)
        {
            [ExtensionSettingsValue] = PolicyValue.String(ExtensionSettings(browser, updateManifestUrl)),
            [UrlBlocklistValue] = PolicyValue.List(UrlBlocklist(permanentHosts))
        };

        // Written every cycle, including the zero, so turning safe search off is an
        // active change rather than a value left stale at 1.
        values[ForceGoogleSafeSearchValue] = PolicyValue.Dword(pinGoogleSafeSearch ? 1 : 0);
        values[ForceBingSafeSearchValue] = PolicyValue.Dword(pinGoogleSafeSearch ? 1 : 0);

        return values;
    }

    /// <summary>
    /// The <c>URLBlocklist</c> entries for the permanent tier.
    /// </summary>
    /// <remarks>
    /// A bare host in <c>URLBlocklist</c> blocks that host and every subdomain, which
    /// is exactly what the permanent tier wants. A path-level pattern is widened to
    /// its whole host here; that is coarser than the rule, which is why this is only
    /// the backstop for the permanent tier. The extension does the path-level work.
    ///
    /// Sorted, so the same rules always produce the same list and the reconciler
    /// does not see a change that is only ordering. The large adult domain list is
    /// not here: it is far past what this policy accepts, and lives in the
    /// extension's static rulesets instead.
    /// </remarks>
    public static IReadOnlyList<string> UrlBlocklist(IEnumerable<string> permanentHosts) =>
        permanentHosts
            .Select(NormaliseHost)
            .Where(h => h.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Take(UrlBlocklistLimit)
            .ToArray();

    private static string NormaliseHost(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return string.Empty;

        var host = pattern.Trim().ToLowerInvariant();

        var scheme = host.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) host = host[(scheme + 3)..];

        var slash = host.IndexOf('/', StringComparison.Ordinal);
        if (slash >= 0) host = host[..slash];

        return host.TrimStart('*', '.');
    }
}

/// <summary>A policy to write: a string, a DWORD, or a list.</summary>
/// <remarks>
/// A list is held as its entries joined by newlines rather than as a collection,
/// so two values with the same entries compare equal. The reconciler decides
/// whether to rewrite a browser's policy by comparing values, and a collection
/// would compare by reference and rewrite every cycle.
/// </remarks>
public readonly record struct PolicyValue(string? StringData, int? DwordData, string? ListData = null)
{
    public bool IsDword => DwordData is not null;

    public bool IsList => ListData is not null;

    /// <summary>The entries of a list value, in order. Empty for any other kind.</summary>
    public IReadOnlyList<string> Items =>
        string.IsNullOrEmpty(ListData) ? [] : ListData.Split('\n');

    public static PolicyValue String(string data) => new(data, null);

    public static PolicyValue Dword(int data) => new(null, data);

    public static PolicyValue List(IEnumerable<string> items) => new(null, null, string.Join('\n', items));
}
