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
/// failure mode never arises. It also carries <c>runtime_blocked_hosts</c>, a
/// coarse backstop that blocks the permanent hosts at the browser level even if the
/// extension is somehow not running.
/// </remarks>
public static class BrowserPolicy
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    /// <summary>The name of the one policy value that force-installs and locks the extension.</summary>
    public const string ExtensionSettingsValue = "ExtensionSettings";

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
    /// <param name="permanentHosts">
    /// Hosts blocked at the browser level as a backstop, independent of the
    /// extension. The permanent tier's hosts go here so they hold even in the gap
    /// before the extension loads.
    /// </param>
    public static string ExtensionSettings(
        ManagedBrowser browser,
        string updateManifestUrl,
        IEnumerable<string> permanentHosts)
    {
        ArgumentNullException.ThrowIfNull(browser);
        ArgumentException.ThrowIfNullOrWhiteSpace(updateManifestUrl);

        var forced = new JsonObject
        {
            ["installation_mode"] = "force_installed",
            ["update_url"] = updateManifestUrl,
            ["toolbar_pin"] = "force_pinned"
        };

        var blockedHosts = new JsonArray();
        foreach (var host in permanentHosts.Select(NormaliseHostPattern).Where(h => h.Length > 0).Distinct())
        {
            blockedHosts.Add(host);
        }

        if (blockedHosts.Count > 0)
        {
            forced["runtime_blocked_hosts"] = blockedHosts;
        }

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
            [ExtensionSettingsValue] = PolicyValue.String(
                ExtensionSettings(browser, updateManifestUrl, permanentHosts))
        };

        // Written every cycle, including the zero, so turning safe search off is an
        // active change rather than a value left stale at 1.
        values[ForceGoogleSafeSearchValue] = PolicyValue.Dword(pinGoogleSafeSearch ? 1 : 0);
        values[ForceBingSafeSearchValue] = PolicyValue.Dword(pinGoogleSafeSearch ? 1 : 0);

        return values;
    }

    /// <summary>
    /// Reduces a URL pattern to a bare host for browser-level host blocking.
    /// </summary>
    /// <remarks>
    /// <c>runtime_blocked_hosts</c> matches on host, so a path-level pattern is
    /// widened to its whole host here. That is coarser than the rule intends, which
    /// is why this is only the backstop for the permanent tier, where whole-host
    /// blocking is exactly what is wanted. The extension does the path-level work.
    /// </remarks>
    private static string NormaliseHostPattern(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return string.Empty;

        var host = pattern.Trim();

        var scheme = host.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) host = host[(scheme + 3)..];

        var slash = host.IndexOf('/', StringComparison.Ordinal);
        if (slash >= 0) host = host[..slash];

        return host.Length == 0 ? string.Empty : $"*://*.{host.TrimStart('*', '.')}/*";
    }
}

/// <summary>A registry value to write: either a string or a DWORD.</summary>
public readonly record struct PolicyValue(string? StringData, int? DwordData)
{
    public bool IsDword => DwordData is not null;

    public static PolicyValue String(string data) => new(data, null);

    public static PolicyValue Dword(int data) => new(null, data);
}
