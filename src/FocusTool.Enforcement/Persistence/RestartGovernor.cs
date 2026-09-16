namespace FocusTool.Enforcement.Persistence;

/// <summary>Why a peer service stopped, as far as the watchdog can tell.</summary>
public enum PeerExitClass
{
    /// <summary>Exited cleanly with a stop actually requested. Do not restart.</summary>
    LegitimateStop = 0,

    /// <summary>Stopped without a stop being requested. The likely tamper case; restart.</summary>
    TamperSuspected = 1,

    /// <summary>Died again almost immediately after a restart. Restart, but back off hard.</summary>
    CrashLoop = 2
}

/// <summary>What the watchdog should do about a peer that just stopped.</summary>
public sealed record RestartDecision(bool ShouldRestart, TimeSpan Delay, PeerExitClass Class);

/// <summary>
/// Decides whether and when to restart a peer that stopped.
/// </summary>
/// <remarks>
/// Pure, so the awkward cases, a legitimate stop, a tamper kill, and a crash loop,
/// are decided by tests rather than by watching a real service misbehave. The
/// watchdog feeds it exit events and does what it says; the kernel handle wait and
/// the service control calls live in the Windows adapter.
///
/// The distinction that matters: a service killed from Task Manager stopped without a
/// stop being requested, so it is restarted at once. A service that starts and then
/// dies within a few seconds is looping on a real fault, and hammering it would just
/// spin, so it backs off hard. Telling these apart is the whole job, because treating
/// a crash loop as tamper burns the CPU and treating tamper as a crash loop leaves the
/// machine unprotected for the backoff.
/// </remarks>
public sealed class RestartGovernor
{
    /// <summary>A peer that dies within this of starting is looping, not being tampered with.</summary>
    public static readonly TimeSpan CrashLoopThreshold = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan[] Backoff =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(4),
        TimeSpan.FromSeconds(8),
        TimeSpan.FromSeconds(30)
    ];

    /// <summary>Backoff once a peer is judged to be crash-looping. Fixed at the cap.</summary>
    public static readonly TimeSpan CrashLoopBackoff = TimeSpan.FromSeconds(30);

    private int _consecutiveFastExits;

    /// <summary>
    /// Classifies a peer exit and says what to do.
    /// </summary>
    /// <param name="ranFor">How long the peer was up before it stopped.</param>
    /// <param name="stopWasRequested">
    /// Whether a service stop was actually requested through the service control
    /// manager. A clean exit that nobody asked for is not legitimate; it is the shape
    /// a forced kill takes.
    /// </param>
    /// <param name="exitCode">The peer's process exit code, where known.</param>
    public RestartDecision Evaluate(TimeSpan ranFor, bool stopWasRequested, int? exitCode)
    {
        // A stop that was genuinely requested, and a clean exit code, is the one case
        // where the peer is meant to be down. Leave it down.
        if (stopWasRequested && exitCode is 0 or null)
        {
            _consecutiveFastExits = 0;
            return new RestartDecision(ShouldRestart: false, TimeSpan.Zero, PeerExitClass.LegitimateStop);
        }

        if (ranFor < CrashLoopThreshold)
        {
            _consecutiveFastExits++;
            return new RestartDecision(ShouldRestart: true, CrashLoopBackoff, PeerExitClass.CrashLoop);
        }

        // A healthy run that ended by a kill. Restart promptly, and reset the ladder
        // because the peer was clearly able to stay up.
        var delay = Backoff[Math.Min(_consecutiveFastExits, Backoff.Length - 1)];
        _consecutiveFastExits = 0;

        return new RestartDecision(ShouldRestart: true, delay, PeerExitClass.TamperSuspected);
    }
}
