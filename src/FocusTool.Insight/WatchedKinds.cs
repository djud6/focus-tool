namespace FocusTool.Insight;

/// <summary>
/// The event names this module counts.
/// </summary>
/// <remarks>
/// <b>These strings are a deliberate duplicate, and they carry a real risk.</b>
///
/// Event categories and kinds are strings rather than a shared enum, so that the
/// enforcement side can add a new tamper reason without the personal side even
/// recompiling. That choice is what makes "the two sides share no types" literally
/// true. The cost lands here: this module cannot reference either side's constants,
/// so it has to restate the names it cares about, and a rename on one side would
/// silently stop a counter incrementing.
///
/// Silently is the dangerous word. A scoreboard that quietly reads zero looks
/// exactly like a week where nothing happened, which is the one failure mode that
/// would not announce itself.
///
/// So the duplication is covered by a test that reads the constants each side
/// actually publishes and asserts these match. The test project is allowed to
/// reference both sides precisely because catching this drift is its job.
/// </remarks>
public static class WatchedKinds
{
    public const string TasksCategory = "tasks";
    public const string PomodoroCategory = "pomodoro";
    public const string EnforcementCategory = "enforcement";

    public const string TaskPlanned = "TaskPlanned";
    public const string TaskCompleted = "TaskCompleted";
    public const string SessionCompleted = "SessionCompleted";

    public const string BlockTriggered = "BlockTriggered";
    public const string UnlockRequested = "UnlockRequested";
    public const string UnlockRequestAbandoned = "UnlockRequestAbandoned";

    /// <summary>
    /// Everything that counts as evidence of the system being worked around.
    /// </summary>
    /// <remarks>
    /// Listed explicitly rather than inferred, because "anything that is not an
    /// ordinary operation" would quietly reclassify every new event kind as
    /// tampering the moment someone added one.
    /// </remarks>
    public static IReadOnlySet<string> TamperKinds { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "ServiceTerminatedUnexpectedly",
        "ServiceStoppedOnRequest",
        "EnforcementSwitchedOff",
        "WatchdogTerminatedUnexpectedly",
        "ServiceConfigAltered",
        "SafeBootRegistrationRemoved",
        "SafeModeBootDetected",
        "HostsFileAltered",
        "BrowserPolicyKeyAltered",
        "ExtensionHeartbeatLost",
        "UnmanagedBrowserTerminated",
        "BrowserLaunchedWithProhibitedFlag",
        "ApplicationRespawnLoop",
        "SystemClockSet",
        "TrustedTimeSourceDisagreement",
        "NewRootCertificateInstalled",
        "AuditChainVerificationFailed",
        "UninstallAttempted",
        "CodeAttemptFailed"
    };
}
