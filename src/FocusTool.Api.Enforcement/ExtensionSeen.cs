namespace FocusTool.Api.Enforcement;

/// <summary>
/// When each browser's extension last fetched the plan, for the status screen.
/// </summary>
/// <remarks>
/// In memory only. It answers "is the extension running in Edge and Chrome right now",
/// which a restart answers again within one poll, so there is nothing worth keeping.
/// It decides nothing: the lockdown when the extension is missing is driven by
/// <see cref="FocusTool.Enforcement.Browser.ExtensionLiveness"/>, which is timed on the
/// monotonic clock. This is only what the screen shows.
///
/// The browser is told from the User-Agent rather than a field the extension sends, so
/// it works for every extension build already installed. Edge's says "Edg/" as well as
/// "Chrome/", so Edge is checked first.
/// </remarks>
public sealed class ExtensionSeen
{
    private readonly object _gate = new();
    private DateTimeOffset? _edge;
    private DateTimeOffset? _chrome;

    /// <summary><c>edge</c>, <c>chrome</c>, or null for anything else.</summary>
    public static string? BrowserFrom(string? userAgent)
    {
        if (string.IsNullOrEmpty(userAgent)) return null;
        if (userAgent.Contains("Edg/", StringComparison.Ordinal)) return "edge";
        if (userAgent.Contains("Chrome/", StringComparison.Ordinal)) return "chrome";
        return null;
    }

    /// <param name="nowUtc">From the schedule clock, so a fetch offline still counts.</param>
    public void Record(string? userAgent, DateTimeOffset nowUtc)
    {
        var browser = BrowserFrom(userAgent);
        if (browser is null) return;

        lock (_gate)
        {
            if (browser == "edge") _edge = nowUtc;
            else _chrome = nowUtc;
        }
    }

    public (DateTimeOffset? EdgeUtc, DateTimeOffset? ChromeUtc) LastSeen()
    {
        lock (_gate) return (_edge, _chrome);
    }
}
