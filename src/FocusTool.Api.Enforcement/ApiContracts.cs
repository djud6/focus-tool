namespace FocusTool.Api.Enforcement;

/// <summary>
/// The wire shapes, matching <c>contracts/openapi.yaml</c> exactly.
/// </summary>
/// <remarks>
/// Kept separate from the domain types on purpose. The contract is published and
/// the UI compiles against types generated from it, so the wire format must not
/// shift because someone renamed a domain property. Enum values travel as the
/// lowercase strings the contract declares rather than as numbers, so reordering
/// an enum cannot silently reinterpret a request.
/// </remarks>
public sealed record ApiTimeWindow(string Day, string Start, string End);

public sealed record ApiRule(
    string Id,
    string Kind,
    string Pattern,
    string Tier,
    ApiTimeWindow[] Windows,
    bool SafeSearch,
    int? BudgetMinutes,
    DateTimeOffset CreatedAtUtc,
    bool TameYouTube = false);

public sealed record ApiRuleSetSnapshot(ApiRule[] Rules, string Version, DateTimeOffset? SavedAtUtc);

public sealed record ApiRuleSetProposal(ApiRule[] Rules, string BaseVersion);

public sealed record ApiChangeReason(string Kind, string Target, string Description, string Severity);

public sealed record ApiChangeClassification(
    string Outcome,
    bool AppliesImmediately,
    bool RequiresWait,
    int? WaitDays,
    string? EffectiveAtLocal,
    ApiChangeReason[] Reasons);

public sealed record ApiProposalApplied(
    string Status,
    ApiChangeClassification Classification,
    ApiRuleSetSnapshot Snapshot);

public sealed record ApiProposalPending(
    string Status,
    ApiChangeClassification Classification,
    ApiUnlockRequest Request);

public sealed record ApiProposalRejected(string Status, ApiChangeClassification Classification);

public sealed record ApiUnlockRequest(
    Guid Id,
    DateTimeOffset? RequestedAtTrustedUtc,
    long ElapsedSeconds,
    long RequiredSeconds,
    string? EffectiveAtLocal,
    bool CountdownRunning,
    ApiChangeClassification Classification,
    ApiRule[] ProposedRules);

public sealed record ApiStatus(
    bool EnforcementActive,
    bool EnforcementSwitchable,
    string TrustedTime,
    DateTimeOffset? TrustedNowUtc,
    int AgreeingTimeSources,
    string EffectiveTimeZone,
    string? PendingTimeZone,
    DateTimeOffset? PendingTimeZoneAdoptsAtTrustedUtc,
    string ServiceVersion,
    ApiExtensionSeen Extensions);

/// <summary>
/// When each browser's extension last fetched the plan, null when not since the service
/// started, and whether the service installs it in that browser from the browser's store.
/// </summary>
public sealed record ApiExtensionSeen(
    DateTimeOffset? EdgeLastSeenUtc,
    DateTimeOffset? ChromeLastSeenUtc,
    bool EdgeInstalledAutomatically = false,
    bool ChromeInstalledAutomatically = false);

public sealed record ApiEnforcementSwitch(bool Enabled);

public sealed record ApiLockState(
    bool CodeIsSet,
    bool EditWindowOpen,
    DateTimeOffset? EditWindowClosesAtTrustedUtc);

/// <summary>
/// A submitted code.
/// </summary>
/// <remarks>
/// Never logged, never echoed, and never returned in any response. It exists in
/// memory for as long as one request takes and no longer. Note honestly that
/// neither a .NET string nor a JavaScript one can be reliably wiped, so short
/// lifetime is the mitigation rather than erasure.
/// </remarks>
public sealed record ApiSetCode(string Code);

/// <summary>
/// The outcome of an attempt, and deliberately nothing else.
/// </summary>
/// <remarks>
/// No attempt count, no remaining tries, no indication of how close it was, and no
/// hint as to whether a code is even set. All of those are information the brief
/// requires not to leak.
/// </remarks>
public sealed record ApiCodeAttemptResult(bool Accepted);

/// <param name="State">none, waiting or ready.</param>
/// <param name="TimeConfirmedOnline">
/// Whether trusted time is available right now. The wait counts either way; this
/// only says whether shut-down time can currently be topped up.
/// </param>
public sealed record ApiUninstallStatus(
    string State,
    long ElapsedSeconds,
    long RequiredSeconds,
    long? ReadyWindowRemainingSeconds,
    DateTimeOffset? RequestedAtTrustedUtc,
    bool TimeConfirmedOnline);

public sealed record ApiProblem(string Title, int Status, string? Detail = null);
