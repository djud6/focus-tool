using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace FocusTool.Enforcement.Browser;

/// <summary>A browser the tool manages.</summary>
/// <remarks>
/// Edge only, by decision. On a Windows PC that is not joined to a domain or to
/// Entra ID, Chrome and Edge refuse to force-install any extension from outside
/// their own stores, so the locked extension has to come from a store. Edge
/// Add-ons is free; the Chrome Web Store charges a developer fee. So Edge is the
/// one browser, fully managed, and Chrome is terminated like every other browser.
/// </remarks>
public sealed record ManagedBrowser(string Name, string PolicyRoot)
{
    public static ManagedBrowser Edge { get; } = new("Edge", @"SOFTWARE\Policies\Microsoft\Edge");

    public static IReadOnlyList<ManagedBrowser> All { get; } = [Edge];
}

/// <summary>What the browser policy is built from on each cycle.</summary>
/// <param name="ExtensionId">
/// The extension's id in Edge Add-ons, or null until it is published. Without it
/// the extension is not force-installed, and every other layer still applies.
/// </param>
/// <param name="PermanentPatterns">The permanent tier, blocked at every moment.</param>
/// <param name="BlockedNowPatterns">Everything the plan blocks right now, schedules applied.</param>
/// <param name="PinSafeSearch">Whether any open window asks for safe search.</param>
public sealed record BrowserPolicyInput(
    string? ExtensionId,
    IReadOnlyCollection<string> PermanentPatterns,
    IReadOnlyCollection<string> BlockedNowPatterns,
    bool PinSafeSearch);

/// <summary>
/// Builds the policy values written to Edge's registry root.
/// </summary>
/// <remarks>
/// Pure, so the exact values headed for the registry can be asserted on any
/// machine. The registry write itself is a thin adapter that only the VM exercises.
///
/// The policy is several independent layers, so that no single failure opens
/// anything up:
///
/// - <b>ExtensionSettings</b> force-installs the extension from Edge Add-ons and
///   greys out Remove and Disable. The extension carries the full adult list and
///   the Reddit filter.
/// - <b>URLBlocklist</b> blocks the permanent tier and everything blocked right
///   now. Edge enforces it itself, so it holds with no extension running, and
///   restarting the browser does nothing to it.
/// - <b>Secure DNS</b> through Cloudflare's family resolver, locked on, refuses
///   adult domains at lookup. Broad rather than exact, and independent of both
///   the extension and the list above.
/// - <b>InPrivate and Guest mode off.</b> Extensions do not run in InPrivate by
///   default, which would make a private window a way around the extension.
/// - <b>Safe search</b> on Google, Bing and YouTube while a window asks for it.
/// </remarks>
public static partial class BrowserPolicy
{
    public const string ExtensionSettingsValue = "ExtensionSettings";

    /// <summary>Edge Add-ons' update service, which force-installed store extensions come from.</summary>
    public const string EdgeAddOnsUpdateUrl = "https://edge.microsoft.com/extensionwebstorebase/v1/crx";

    /// <summary>The browser's own URL blocklist, a list policy stored as a numbered subkey.</summary>
    public const string UrlBlocklistValue = "URLBlocklist";

    /// <summary>
    /// The most entries the browser accepts in <c>URLBlocklist</c>. Beyond this the
    /// policy is ignored, so the list is capped rather than risking the whole layer.
    /// The permanent tier is placed first, so it is never the part that is cut.
    /// </summary>
    public const int UrlBlocklistLimit = 1000;

    public const string DnsOverHttpsModeValue = "DnsOverHttpsMode";
    public const string DnsOverHttpsTemplatesValue = "DnsOverHttpsTemplates";

    /// <summary>Cloudflare's free resolver that refuses malware and adult domains.</summary>
    public const string FamilyDnsTemplate = "https://family.cloudflare-dns.com/dns-query";

    public const string InPrivateModeAvailabilityValue = "InPrivateModeAvailability";
    public const string GuestModeValue = "BrowserGuestModeEnabled";

    public const string ForceGoogleSafeSearchValue = "ForceGoogleSafeSearch";
    public const string ForceBingSafeSearchValue = "ForceBingSafeSearch";
    public const string ForceYouTubeRestrictValue = "ForceYouTubeRestrict";

    [GeneratedRegex("^[a-p]{32}$")]
    private static partial Regex ExtensionIdFormat();

    /// <summary>True for a well-formed extension id: 32 characters from a to p.</summary>
    public static bool IsValidExtensionId(string? id) => id is not null && ExtensionIdFormat().IsMatch(id);

    /// <summary>The <c>ExtensionSettings</c> JSON.</summary>
    public static string ExtensionSettings(string? extensionId)
    {
        var settings = new JsonObject
        {
            // Every other extension stays allowed, so this locks ours without turning
            // the browser into a locked-down appliance.
            ["*"] = new JsonObject { ["installation_mode"] = "allowed" }
        };

        if (IsValidExtensionId(extensionId))
        {
            settings[extensionId!] = new JsonObject
            {
                ["installation_mode"] = "force_installed",
                ["update_url"] = EdgeAddOnsUpdateUrl,
                ["toolbar_state"] = "force_shown"
            };
        }

        return settings.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }

    /// <summary>Every policy value for a browser, as name/data pairs ready to write.</summary>
    public static IReadOnlyDictionary<string, PolicyValue> AllValues(BrowserPolicyInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        return new Dictionary<string, PolicyValue>(StringComparer.Ordinal)
        {
            [ExtensionSettingsValue] = PolicyValue.String(ExtensionSettings(input.ExtensionId)),
            [UrlBlocklistValue] = PolicyValue.List(UrlBlocklist(input.PermanentPatterns, input.BlockedNowPatterns)),

            [DnsOverHttpsModeValue] = PolicyValue.String("secure"),
            [DnsOverHttpsTemplatesValue] = PolicyValue.String(FamilyDnsTemplate),

            // 1 is "InPrivate mode disabled".
            [InPrivateModeAvailabilityValue] = PolicyValue.Dword(1),
            [GuestModeValue] = PolicyValue.Dword(0),

            // Written every cycle, including the zero, so turning safe search off is an
            // active change rather than a value left stale from an earlier window.
            [ForceGoogleSafeSearchValue] = PolicyValue.Dword(input.PinSafeSearch ? 1 : 0),
            // Bing: 0 off, 2 strict.
            [ForceBingSafeSearchValue] = PolicyValue.Dword(input.PinSafeSearch ? 2 : 0),
            // YouTube: 0 off, 1 moderate. Strict hides too much ordinary content.
            [ForceYouTubeRestrictValue] = PolicyValue.Dword(input.PinSafeSearch ? 1 : 0)
        };
    }

    /// <summary>
    /// The <c>URLBlocklist</c> entries: the permanent tier, then everything blocked now.
    /// </summary>
    /// <remarks>
    /// A pattern keeps its path, because the blocklist format accepts one:
    /// "reddit.com/r/all" blocks that listing and not all of Reddit, which is what
    /// the rule means. A bare host blocks the host and every subdomain.
    ///
    /// The permanent tier comes first and is sorted on its own, so when the cap
    /// bites it cuts the scheduled end, never the permanent one, and the same rules
    /// always produce the same list.
    /// </remarks>
    public static IReadOnlyList<string> UrlBlocklist(
        IEnumerable<string> permanentPatterns,
        IEnumerable<string>? blockedNowPatterns = null)
    {
        var permanent = Normalise(permanentPatterns).ToArray();
        var seen = new HashSet<string>(permanent, StringComparer.Ordinal);
        var rest = Normalise(blockedNowPatterns ?? []).Where(seen.Add);

        return permanent.Concat(rest).Take(UrlBlocklistLimit).ToArray();
    }

    private static IEnumerable<string> Normalise(IEnumerable<string> patterns) =>
        patterns
            .Select(NormalisePattern)
            .Where(p => p.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

    private static string NormalisePattern(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return string.Empty;

        var value = pattern.Trim().ToLowerInvariant();

        var scheme = value.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) value = value[(scheme + 3)..];

        value = value.TrimStart('*', '.').TrimEnd('*');
        return value.EndsWith('/') ? value.TrimEnd('/') : value;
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
