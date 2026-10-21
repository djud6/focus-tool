namespace FocusTool.Enforcement;

/// <summary>
/// The canonical event names the enforcement side writes to the Insight Log.
/// </summary>
/// <remarks>
/// This list lives here rather than in the shared contract on purpose. Adding a
/// new tamper reason must not require touching anything the personal modules
/// compile against. See the remarks on InsightEvent for the full reasoning.
/// </remarks>
public static class EnforcementInsightKinds
{
    public const string Category = "enforcement";

    // Ordinary operation. These are the numbers the scoreboard trends downward.
    public const string BlockTriggered = "BlockTriggered";
    public const string ScheduledWindowOpened = "ScheduledWindowOpened";
    public const string ScheduledWindowClosed = "ScheduledWindowClosed";
    public const string RulesTightened = "RulesTightened";

    // Unlock lifecycle.
    public const string UnlockRequested = "UnlockRequested";
    public const string UnlockRequestEdited = "UnlockRequestEdited";
    public const string UnlockRequestAbandoned = "UnlockRequestAbandoned";
    public const string UnlockRequestCompleted = "UnlockRequestCompleted";
    public const string ForbiddenChangeRejected = "ForbiddenChangeRejected";

    // Breaks. Unplanned ones carry their reason as a tag.
    public const string BreakRequested = "BreakRequested";
    public const string BreakStarted = "BreakStarted";
    public const string BreakEnded = "BreakEnded";
    public const string BreakEndedEarly = "BreakEndedEarly";
    public const string BreakCancelledDuringWait = "BreakCancelledDuringWait";
    public const string BreakEndedByRestart = "BreakEndedByRestart";
    public const string PlannedBreakBooked = "PlannedBreakBooked";
    public const string BreakSettingsTightened = "BreakSettingsTightened";
    public const string BreakSettingsLoosenRequested = "BreakSettingsLoosenRequested";
    public const string BreakSettingsLoosened = "BreakSettingsLoosened";

    // Tamper. Recorded rather than merely prevented, because the brief chose
    // evidence over the pretence of prevention.
    public const string ServiceTerminatedUnexpectedly = "ServiceTerminatedUnexpectedly";
    public const string ServiceStoppedOnRequest = "ServiceStoppedOnRequest";
    public const string EnforcementSwitchedOff = "EnforcementSwitchedOff";
    public const string WatchdogTerminatedUnexpectedly = "WatchdogTerminatedUnexpectedly";
    public const string ServiceConfigAltered = "ServiceConfigAltered";
    public const string SafeBootRegistrationRemoved = "SafeBootRegistrationRemoved";
    public const string SafeModeBootDetected = "SafeModeBootDetected";
    public const string HostsFileAltered = "HostsFileAltered";
    public const string BrowserPolicyKeyAltered = "BrowserPolicyKeyAltered";
    public const string ExtensionHeartbeatLost = "ExtensionHeartbeatLost";
    public const string UnmanagedBrowserTerminated = "UnmanagedBrowserTerminated";
    public const string BrowserLaunchedWithProhibitedFlag = "BrowserLaunchedWithProhibitedFlag";
    public const string BlockedApplicationTerminated = "BlockedApplicationTerminated";
    public const string ApplicationRespawnLoop = "ApplicationRespawnLoop";
    /// <summary>
    /// A schedule was judged using the machine own clock because trusted time was
    /// not available, which happens after a restart with no network.
    /// </summary>
    /// <remarks>
    /// Recorded, not scored. An offline reboot is ordinary, so counting it as
    /// tampering would cry wolf and inflate the reliance figure. It is here so that
    /// if a window ever opened early, there is a row showing the clock was in play.
    /// </remarks>
    public const string SystemClockUsedForSchedules = "SystemClockUsedForSchedules";

    public const string SystemClockSet = "SystemClockSet";
    public const string TrustedTimeUnavailable = "TrustedTimeUnavailable";
    public const string TrustedTimeSourceDisagreement = "TrustedTimeSourceDisagreement";
    public const string TimeZoneChangeObserved = "TimeZoneChangeObserved";
    public const string TimeZoneAdoptionDeferred = "TimeZoneAdoptionDeferred";
    public const string NewRootCertificateInstalled = "NewRootCertificateInstalled";
    public const string AuditChainVerificationFailed = "AuditChainVerificationFailed";
    public const string UninstallAttempted = "UninstallAttempted";

    // Uninstall lifecycle. The wait is one day on the machine's own timer.
    public const string UninstallRequested = "UninstallRequested";
    public const string UninstallAbandoned = "UninstallAbandoned";
    public const string UninstallWaitServed = "UninstallWaitServed";
    public const string UninstallWindowLapsed = "UninstallWindowLapsed";

    /// <summary>
    /// Trusted time said more had passed than one top-up may credit: a long
    /// absence with the machine off, or a reading worth looking at.
    /// </summary>
    public const string UninstallWaitCreditCapped = "UninstallWaitCreditCapped";

    /// <summary>
    /// A failed code attempt. Carries a timestamp and nothing else, ever.
    /// </summary>
    /// <remarks>
    /// No length, no prefix, no attempt counter, no proximity. The count is
    /// Insight Log data and must never be surfaced during code entry, because an
    /// attempt counter is itself a signal about whether a code is even set.
    /// </remarks>
    public const string CodeAttemptFailed = "CodeAttemptFailed";
}
