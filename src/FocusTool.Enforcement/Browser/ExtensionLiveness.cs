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
    InstallProbeResult Probe();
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

    private long? _lastBeatTicks;
    private long? _edgeRunningSinceTicks;
    private bool _removed;

    public ExtensionLiveness(IMonotonicClock clock) =>
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    /// <summary>A check-in from the extension.</summary>
    public void RecordBeat()
    {
        lock (_gate)
        {
            _lastBeatTicks = _clock.Ticks;
            _removed = false;
        }
    }

    /// <summary>The extension reported its own removal, through its uninstall address.</summary>
    public void RecordRemoved()
    {
        lock (_gate)
        {
            _removed = true;
            _lastBeatTicks = null;
        }
    }

    public ExtensionPresence Evaluate(bool edgeRunning, InstallProbeResult probe)
    {
        lock (_gate)
        {
            var now = _clock.Ticks;

            if (!edgeRunning)
            {
                _edgeRunningSinceTicks = null;
                // Known to be gone: stay locked, so the next launch lands on the
                // extensions page rather than on an unfiltered browser.
                return _removed || probe == InstallProbeResult.NotInstalled
                    ? ExtensionPresence.Missing
                    : ExtensionPresence.EdgeNotRunning;
            }

            // A reboot restarts the monotonic clock; a baseline from before it is meaningless.
            if (_edgeRunningSinceTicks is { } since && since > now) _edgeRunningSinceTicks = null;
            if (_lastBeatTicks is { } beat && beat > now) _lastBeatTicks = null;

            _edgeRunningSinceTicks ??= now;

            if (_removed || probe == InstallProbeResult.NotInstalled) return ExtensionPresence.Missing;

            if (_lastBeatTicks is { } last && TimeSpan.FromTicks(now - last) <= StaleAfter)
            {
                return ExtensionPresence.Present;
            }

            return TimeSpan.FromTicks(now - _edgeRunningSinceTicks.Value) < StartupGrace
                ? ExtensionPresence.Starting
                : ExtensionPresence.Missing;
        }
    }
}
