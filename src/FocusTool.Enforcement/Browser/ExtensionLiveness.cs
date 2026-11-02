using FocusTool.Time;

namespace FocusTool.Enforcement.Browser;

/// <summary>The extension's fixed identity.</summary>
public static class ExtensionIdentity
{
    /// <summary>
    /// The id of the extension installed from its folder.
    /// </summary>
    /// <remarks>
    /// Pinned by the public key in extension/manifest.json, so it is the same on
    /// every machine and every install path. The extension's test suite derives the
    /// id from that key and fails if it stops matching this value.
    /// </remarks>
    public const string UnpackedId = "nhiblgakephenlijdmcmlnmibaeifiig";

    /// <summary>
    /// The id Edge Add-ons gives the published extension, or null until it is published.
    /// </summary>
    /// <remarks>
    /// A store listing is the one way a personal PC lets a browser lock an extension
    /// in place, so once this is set the service installs the extension in Edge itself
    /// through policy and nobody loads a folder. The store assigns the id, because a
    /// store upload may not carry the manifest key. See docs/launch.md.
    /// </remarks>
    public static string? EdgeAddOnsId { get; } = null;

    /// <summary>The id the Chrome Web Store gives the published extension, or null until then.</summary>
    public static string? ChromeWebStoreId { get; } = null;

    /// <summary>The published ids, whichever exist.</summary>
    public static IReadOnlyList<string> StoreIds { get; } =
        new[] { EdgeAddOnsId, ChromeWebStoreId }.OfType<string>().ToArray();

    /// <summary>
    /// Every id the extension may be installed under: from its folder, or from either
    /// store. Edge can install from the Chrome Web Store too, so both store ids count
    /// in both browsers.
    /// </summary>
    public static IReadOnlyList<string> AllIds { get; } = [UnpackedId, .. StoreIds];
}

/// <summary>Where the extension stands, as far as enforcement is concerned.</summary>
public enum ExtensionPresence
{
    /// <summary>Edge is not running and nothing says the extension is gone.</summary>
    EdgeNotRunning = 0,

    /// <summary>Edge has just started; the extension has a moment to check in.</summary>
    Starting = 1,

    /// <summary>Installed, enabled, and checking in.</summary>
    Present = 2,

    /// <summary>Not installed, disabled, removed, or silent. Edge is locked down.</summary>
    Missing = 3
}

/// <summary>What Edge's own profile settings say about the extension.</summary>
public enum InstallProbeResult
{
    /// <summary>Installed and enabled in every Edge profile found.</summary>
    Installed = 0,

    /// <summary>Absent or disabled in at least one profile.</summary>
    NotInstalled = 1,

    /// <summary>The settings could not be read. Check-ins alone decide.</summary>
    Unknown = 2
}

/// <summary>Reads Edge's profile settings for the extension. Behind an interface so it can be faked.</summary>
public interface IExtensionInstallProbe
{
    /// <summary>Edge's profiles.</summary>
    InstallProbeResult Probe();

    /// <summary>
    /// <paramref name="browser"/>'s profiles. A probe that only knows Edge answers
    /// Unknown for the others, which never locks a browser on its own.
    /// </summary>
    InstallProbeResult Probe(ManagedBrowser browser) =>
        browser == ManagedBrowser.Edge ? Probe() : InstallProbeResult.Unknown;
}

/// <summary>
/// Decides whether the extension is really there.
/// </summary>
/// <remarks>
/// The extension is loaded from a folder rather than force-installed from a store,
/// so the browser does not stop it being removed or switched off. Enforcement makes
/// that pointless instead: while the extension is missing, Edge's policy blocks
/// every site except the extensions page, so the only thing the browser can do is
/// put the extension back. Removing it, disabling it, turning off developer mode,
/// resetting settings, or launching Edge with extensions disabled all end the same
/// way, because each one stops the check-ins.
///
/// Two independent signals, because either alone can be faked or can fail:
///
/// - <b>Check-ins</b> arrive every ten seconds from the running extension. They
///   prove it is running, but the endpoint has no secret a script could not copy,
///   so a loop posting fake check-ins would keep a removed extension "present".
/// - <b>Edge's profile settings</b> say whether the extension is installed and
///   enabled. A script cannot fake those without Edge noticing, but they say
///   nothing about whether it is actually running.
///
/// Present needs a recent check-in and settings that do not contradict it.
///
/// Time is the monotonic clock, not trusted time, so this works offline and after a
/// reboot with no network, when trusted time is unavailable and check-ins would
/// otherwise go unrecorded and lock the browser for no reason.
/// </remarks>
public sealed class ExtensionLiveness
{
    /// <summary>Three missed check-ins, allowing for a service worker being restarted by its alarm.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(45);

    /// <summary>How long a newly started Edge has to produce its first check-in.</summary>
    public static readonly TimeSpan StartupGrace = TimeSpan.FromSeconds(20);

    private readonly IMonotonicClock _clock;
    private readonly object _gate = new();
    private readonly Dictionary<string, State> _browsers = new(StringComparer.Ordinal);

    public ExtensionLiveness(IMonotonicClock clock) =>
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    /// <summary>A check-in from the extension in Edge. Kept for callers written before Chrome.</summary>
    public void RecordBeat() => RecordBeat(ManagedBrowser.Edge);

    /// <summary>A check-in from the extension in <paramref name="browser"/>.</summary>
    public void RecordBeat(ManagedBrowser browser)
    {
        lock (_gate)
        {
            var state = For(browser);
            state.LastBeatTicks = _clock.Ticks;
            state.Removed = false;
        }
    }

    /// <summary>The extension in Edge reported its own removal. Kept for callers written before Chrome.</summary>
    public void RecordRemoved() => RecordRemoved(ManagedBrowser.Edge);

    /// <summary>The extension reported its own removal, through its uninstall address.</summary>
    public void RecordRemoved(ManagedBrowser browser)
    {
        lock (_gate)
        {
            var state = For(browser);
            state.Removed = true;
            state.LastBeatTicks = null;
        }
    }

    /// <summary>Edge's presence. Kept for callers written before Chrome.</summary>
    public ExtensionPresence Evaluate(bool edgeRunning, InstallProbeResult probe) =>
        Evaluate(ManagedBrowser.Edge, edgeRunning, probe);

    /// <summary>Whether the extension is there in <paramref name="browser"/>, judged on its own.</summary>
    public ExtensionPresence Evaluate(ManagedBrowser browser, bool running, InstallProbeResult probe)
    {
        lock (_gate)
        {
            var state = For(browser);
            var now = _clock.Ticks;

            if (!running)
            {
                state.RunningSinceTicks = null;
                // Known to be gone: stay locked, so the next launch lands on the
                // extensions page rather than on an unfiltered browser.
                return state.Removed || probe == InstallProbeResult.NotInstalled
                    ? ExtensionPresence.Missing
                    : ExtensionPresence.EdgeNotRunning;
            }

            // A reboot restarts the monotonic clock; a baseline from before it is meaningless.
            if (state.RunningSinceTicks is { } since && since > now) state.RunningSinceTicks = null;
            if (state.LastBeatTicks is { } beat && beat > now) state.LastBeatTicks = null;

            state.RunningSinceTicks ??= now;

            if (state.Removed || probe == InstallProbeResult.NotInstalled) return ExtensionPresence.Missing;

            if (state.LastBeatTicks is { } last && TimeSpan.FromTicks(now - last) <= StaleAfter)
            {
                return ExtensionPresence.Present;
            }

            return TimeSpan.FromTicks(now - state.RunningSinceTicks.Value) < StartupGrace
                ? ExtensionPresence.Starting
                : ExtensionPresence.Missing;
        }
    }

    private State For(ManagedBrowser browser)
    {
        ArgumentNullException.ThrowIfNull(browser);

        if (!_browsers.TryGetValue(browser.Key, out var state))
        {
            state = new State();
            _browsers[browser.Key] = state;
        }

        return state;
    }

    private sealed class State
    {
        public long? LastBeatTicks;
        public long? RunningSinceTicks;
        public bool Removed;
    }
}
