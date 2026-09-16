using System.Diagnostics;
using FocusTool.Contracts.Insight;
using FocusTool.Core.Storage;
using FocusTool.Enforcement;
using FocusTool.Time;

namespace FocusTool.Api.Enforcement;

public sealed record LockStatus(bool CodeIsSet, bool EditWindowOpen, DateTimeOffset? EditWindowClosesAtTrustedUtc);

public enum SetCodeResult
{
    Set = 0,

    /// <summary>Rules are locked, so a new code cannot be chosen. Serve the wait first.</summary>
    NoEditWindow = 1,

    TooShort = 2
}

/// <summary>
/// The commitment code and the edit window it closes.
/// </summary>
/// <remarks>
/// The flow the brief describes: request a change, wait seven days, the window
/// opens, edit freely, then re-lock with a new code typed blind. That last step is
/// what makes this a <i>renewable</i> commitment rather than a permanent one, and
/// it is why the worst case is a single cycle rather than being locked out forever.
///
/// The window is one hour of trusted time, and closing it early by setting a new
/// code is always allowed. An hour is long enough to think, short enough that
/// walking away from the machine does not leave the door open all day.
/// </remarks>
public sealed class CommitmentLockService
{
    /// <summary>How long editing stays open once a wait has been served.</summary>
    public static readonly TimeSpan EditWindowDuration = TimeSpan.FromHours(1);

    /// <summary>
    /// Every attempt takes at least this long, whatever the outcome.
    /// </summary>
    /// <remarks>
    /// Without a floor, the response time distinguishes "no code is set" from
    /// "wrong code", and a fast rejection would say the hash comparison never ran.
    /// The brief requires that a failed attempt reveals nothing about how close it
    /// was, and that includes how quickly it failed.
    /// </remarks>
    public static readonly TimeSpan UniformResponseTime = TimeSpan.FromMilliseconds(750);

    private readonly ILockStore _store;
    private readonly ITrustedClock _clock;
    private readonly IInsightSink _insight;

    public CommitmentLockService(ILockStore store, ITrustedClock clock, IInsightSink insight)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _insight = insight ?? throw new ArgumentNullException(nameof(insight));
    }

    public async Task<LockStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var state = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);

        return new LockStatus(state.CodeIsSet, IsWindowOpen(state), state.EditWindowClosesAtTrustedUtc);
    }

    /// <summary>
    /// True while rules may be edited freely.
    /// </summary>
    /// <remarks>
    /// Also true before any code has ever been set, which is the initial install.
    /// Nothing is being protected yet at that point, and refusing to let someone
    /// configure the tool before they have locked it would make it unusable.
    /// </remarks>
    public async Task<bool> IsEditingOpenAsync(CancellationToken cancellationToken = default)
    {
        var state = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);

        return !state.CodeIsSet || IsWindowOpen(state);
    }

    public async Task<SetCodeResult> SetCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        var state = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);

        if (state.CodeIsSet && !IsWindowOpen(state))
        {
            return SetCodeResult.NoEditWindow;
        }

        if (string.IsNullOrWhiteSpace(code) || code.Length < CommitmentLock.MinimumCodeLength)
        {
            return SetCodeResult.TooShort;
        }

        // Setting a code closes the window immediately. Re-locking is the whole
        // point of the action, so leaving the door open afterwards would undo it.
        await _store.SaveAsync(CommitmentLock.Derive(code), cancellationToken).ConfigureAwait(false);

        return SetCodeResult.Set;
    }

    /// <summary>
    /// Checks a submitted code, taking the same time whatever the answer.
    /// </summary>
    public async Task<bool> AttemptAsync(string? code, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        var state = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        var accepted = CommitmentLock.Verify(code, state);

        if (!accepted)
        {
            // A timestamp and nothing else. Never the code, its length, a prefix, or
            // how many attempts there have been. The count is Insight Log data and
            // must never surface during entry, because an attempt counter is itself
            // a signal about whether a code exists.
            await RecordFailedAttempt(cancellationToken).ConfigureAwait(false);
        }

        var remaining = UniformResponseTime - stopwatch.Elapsed;
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, cancellationToken).ConfigureAwait(false);
        }

        return accepted;
    }

    /// <summary>Opens an edit window, called when a seven-day wait has been served.</summary>
    public async Task OpenEditWindowAsync(CancellationToken cancellationToken = default)
    {
        if (_clock.TryGetNowUtc() is not { } now) return;

        var state = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);

        await _store
            .SaveAsync(state with { EditWindowClosesAtTrustedUtc = now + EditWindowDuration }, cancellationToken)
            .ConfigureAwait(false);
    }

    private bool IsWindowOpen(LockState state)
    {
        if (state.EditWindowClosesAtTrustedUtc is not { } closesAt) return false;

        // No trusted time means the window cannot be shown to be open, so it is
        // treated as closed. Failing toward locked is the right direction.
        return _clock.TryGetNowUtc() is { } now && now < closesAt;
    }

    private async Task RecordFailedAttempt(CancellationToken cancellationToken)
    {
        if (_clock.TryGetNowUtc() is not { } now) return;

        await _insight.RecordAsync(
            new InsightEvent(
                Guid.NewGuid(),
                now,
                EnforcementInsightKinds.Category,
                EnforcementInsightKinds.CodeAttemptFailed,
                new Dictionary<string, string>()),
            cancellationToken).ConfigureAwait(false);
    }
}
