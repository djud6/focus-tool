namespace FocusTool.Enforcement.Browser;

/// <summary>A browser the tool manages.</summary>
/// <remarks>
/// Edge and Chrome (planning-brief-v3.md). On a Windows PC that is not joined to a
/// domain or to Entra ID, neither will force-install an extension from outside its
/// store, and publishing was ruled out. So the extension is loaded from a folder in
/// each, and enforcement makes removing it pointless rather than impossible: see
/// <see cref="ExtensionLiveness"/>. Every other browser is terminated.
///
/// Both are Chromium, so the policies and the profile settings share a format; what
/// differs is named here.
/// </remarks>
/// <param name="Key">The name the extension reports itself under: <c>edge</c> or <c>chrome</c>.</param>
/// <param name="ExecutableName">The browser process, which decides whether it is running.</param>
/// <param name="UserDataPath">Its profile folder under a user's local application data.</param>
/// <param name="PrivateModeValue">The policy that turns off its private windows.</param>
/// <param name="AddProfileValue">The policy that stops new profiles being added.</param>
/// <param name="ForcesBingSafeSearch">Whether it has a Bing safe-search policy. Chrome does not.</param>
public sealed record ManagedBrowser(
    string Name,
    string Key,
    string PolicyRoot,
    string ExtensionsPage,
    string ExecutableName,
    string UserDataPath,
    string PrivateModeValue,
    string AddProfileValue,
    bool ForcesBingSafeSearch)
{
    public static ManagedBrowser Edge { get; } = new(
        "Edge",
        "edge",
        @"SOFTWARE\Policies\Microsoft\Edge",
        "edge://extensions",
        "msedge.exe",
        @"Microsoft\Edge\User Data",
        "InPrivateModeAvailability",
        "BrowserAddProfileEnabled",
        ForcesBingSafeSearch: true);

    public static ManagedBrowser Chrome { get; } = new(
        "Chrome",
        "chrome",
        @"SOFTWARE\Policies\Google\Chrome",
        "chrome://extensions",
        "chrome.exe",
        @"Google\Chrome\User Data",
        "IncognitoModeAvailability",
        "BrowserAddPersonEnabled",
        ForcesBingSafeSearch: false);

    public static IReadOnlyList<ManagedBrowser> All { get; } = [Edge, Chrome];

    /// <summary>The browser an extension reported, or Edge when it named none, as older builds did not.</summary>
    public static ManagedBrowser FromKey(string? key) =>
        All.FirstOrDefault(b => string.Equals(b.Key, key, StringComparison.OrdinalIgnoreCase)) ?? Edge;
}

/// <summary>What the browser policy is built from on each cycle.</summary>
/// <param name="Presence">Whether the extension is there. Missing locks the browser down.</param>
/// <param name="PermanentPatterns">The permanent tier, blocked at every moment.</param>
/// <param name="BlockedNowPatterns">Everything the plan blocks right now, schedules applied.</param>
/// <param name="PinSafeSearch">Whether any open window asks for safe search.</param>
public sealed record BrowserPolicyInput(
    ExtensionPresence Presence,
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
/// - <b>Lockdown while the extension is missing.</b> URLBlocklist becomes every
///   site and URLAllowlist the extensions page alone, so a browser without the
///   extension can do nothing except have it put back. The extension carries the
///   full adult list and the Reddit filter.
/// - <b>URLBlocklist</b> blocks the permanent tier and everything blocked right
///   now. Edge enforces it itself, so it holds with no extension running, and
///   restarting the browser does nothing to it.
/// - <b>Secure DNS</b> through Cloudflare's family resolver, locked on, refuses
///   adult domains at lookup. Broad rather than exact, and independent of both
///   the extension and the list above.
/// - <b>InPrivate, Guest mode and new profiles off.</b> Extensions do not run in
///   InPrivate by default, and a new profile would not have the extension, so any
///   of the three would be a browser without it.
/// - <b>Safe search</b> on Google, Bing and YouTube while a window asks for it.
/// </remarks>
public static class BrowserPolicy
{
    /// <summary>The browser's own URL blocklist, a list policy stored as a numbered subkey.</summary>
    public const string UrlBlocklistValue = "URLBlocklist";

    /// <summary>
    /// The most entries the browser accepts in <c>URLBlocklist</c>. Beyond this the
    /// policy is ignored, so the list is capped rather than risking the whole layer.
    /// The permanent tier is placed first, so it is never the part that is cut.
    /// </summary>
    public const int UrlBlocklistLimit = 1000;

    /// <summary>Exceptions to URLBlocklist. Used only by the lockdown.</summary>
    public const string UrlAllowlistValue = "URLAllowlist";

    /// <summary>Edge's extensions page, the one page a locked-down Edge can open.</summary>
    public const string ExtensionsPage = "edge://extensions";

    public const string DnsOverHttpsModeValue = "DnsOverHttpsMode";
    public const string DnsOverHttpsTemplatesValue = "DnsOverHttpsTemplates";

    /// <summary>Cloudflare's free resolver that refuses malware and adult domains.</summary>
    public const string FamilyDnsTemplate = "https://family.cloudflare-dns.com/dns-query";

    public const string InPrivateModeAvailabilityValue = "InPrivateModeAvailability";
    public const string IncognitoModeAvailabilityValue = "IncognitoModeAvailability";
    public const string GuestModeValue = "BrowserGuestModeEnabled";
    public const string AddProfileValue = "BrowserAddProfileEnabled";
    public const string AddPersonValue = "BrowserAddPersonEnabled";

    public const string ForceGoogleSafeSearchValue = "ForceGoogleSafeSearch";
    public const string ForceBingSafeSearchValue = "ForceBingSafeSearch";
    public const string ForceYouTubeRestrictValue = "ForceYouTubeRestrict";

    /// <summary>
    /// Every value this tool writes to any browser, and therefore everything it removes
    /// when it stops. Nothing else under a browser's policy root is touched. Clearing a
    /// name one browser never had is harmless.
    /// </summary>
    public static IReadOnlyList<string> ManagedValueNames { get; } =
    [
        UrlBlocklistValue,
        UrlAllowlistValue,
        DnsOverHttpsModeValue,
        DnsOverHttpsTemplatesValue,
        InPrivateModeAvailabilityValue,
        IncognitoModeAvailabilityValue,
        GuestModeValue,
        AddProfileValue,
        AddPersonValue,
        ForceGoogleSafeSearchValue,
        ForceBingSafeSearchValue,
        ForceYouTubeRestrictValue
    ];

    /// <summary>Edge's policy values. Kept for callers written before Chrome was managed.</summary>
    public static IReadOnlyDictionary<string, PolicyValue> AllValues(BrowserPolicyInput input) =>
        AllValues(ManagedBrowser.Edge, input);

    /// <summary>Every policy value for a browser, as name/data pairs ready to write.</summary>
    public static IReadOnlyDictionary<string, PolicyValue> AllValues(ManagedBrowser browser, BrowserPolicyInput input)
    {
        ArgumentNullException.ThrowIfNull(browser);
        ArgumentNullException.ThrowIfNull(input);

        var lockdown = input.Presence == ExtensionPresence.Missing;

        var values = new Dictionary<string, PolicyValue>(StringComparer.Ordinal)
        {
            // Both lists are written every cycle, so leaving the lockdown is an active
            // change rather than a "*" left behind in the registry.
            [UrlBlocklistValue] = PolicyValue.List(
                lockdown ? ["*"] : UrlBlocklist(input.PermanentPatterns, input.BlockedNowPatterns)),
            [UrlAllowlistValue] = PolicyValue.List(lockdown ? [browser.ExtensionsPage] : []),

            [DnsOverHttpsModeValue] = PolicyValue.String("secure"),
            [DnsOverHttpsTemplatesValue] = PolicyValue.String(FamilyDnsTemplate),

            // 1 is "private windows disabled", in both browsers' versions of the policy.
            [browser.PrivateModeValue] = PolicyValue.Dword(1),
            [GuestModeValue] = PolicyValue.Dword(0),
            [browser.AddProfileValue] = PolicyValue.Dword(0),

            // Written every cycle, including the zero, so turning safe search off is an
            // active change rather than a value left stale from an earlier window.
            [ForceGoogleSafeSearchValue] = PolicyValue.Dword(input.PinSafeSearch ? 1 : 0),
            // YouTube: 0 off, 1 moderate. Strict hides too much ordinary content.
            [ForceYouTubeRestrictValue] = PolicyValue.Dword(input.PinSafeSearch ? 1 : 0)
        };

        // Bing: 0 off, 2 strict. Edge only; Chrome has no such policy.
        if (browser.ForcesBingSafeSearch)
        {
            values[ForceBingSafeSearchValue] = PolicyValue.Dword(input.PinSafeSearch ? 2 : 0);
        }

        return values;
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
