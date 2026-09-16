using FocusTool.Core.Storage;
using FocusTool.Time;

namespace FocusTool.Api.Enforcement;

/// <summary>
/// Measures the wait on this machine with the trusted clock.
/// </summary>
/// <remarks>
/// This is the behaviour the tool had before the remote store existed, moved here
/// unchanged. It is used when no remote store is configured. It is honest about its
/// ceiling: the countdown lives in a file this machine's administrator can edit.
/// The remote authority is the answer to that; this is what works until it is
/// deployed.
///
/// Credits accumulate elapsed time between trusted readings rather than counting
/// down to a deadline, so moving the system clock pauses the wait at worst and
/// never shortens it.
/// </remarks>
public sealed class LocalUnlockAuthority : IUnlockAuthority
{
    private readonly IUnlockRequestStore _store;
    private readonly ITrustedClock _clock;

    public LocalUnlockAuthority(IUnlockRequestStore store, ITrustedClock clock)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public Task OpenedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public async Task<PendingUnlockRequest> RefreshAsync(
        PendingUnlockRequest request,
        CancellationToken cancellationToken = default)
    {
        // Time is not trusted, so the countdown pauses. Restrictions stay on.
        if (_clock.TryGetNowUtc() is not { } trustedNow) return request;

        var outcome = new UnlockCountdown
        {
            Elapsed = TimeSpan.FromSeconds(request.ElapsedSeconds),
            LastCreditedTrustedUtc = request.LastCreditedTrustedUtc
        }.Credit(trustedNow);

        if (outcome.Credited == TimeSpan.Zero
            && outcome.Countdown.LastCreditedTrustedUtc == request.LastCreditedTrustedUtc)
        {
            return request;
        }

        var updated = request with
        {
            ElapsedSeconds = (long)outcome.Countdown.Elapsed.TotalSeconds,
            LastCreditedTrustedUtc = outcome.Countdown.LastCreditedTrustedUtc,
            RequestedAtTrustedUtc = request.RequestedAtTrustedUtc ?? trustedNow
        };

        await _store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);

        return updated;
    }

    public async Task<bool> IsServedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default)
    {
        var refreshed = await RefreshAsync(request, cancellationToken).ConfigureAwait(false);

        return TimeSpan.FromSeconds(refreshed.ElapsedSeconds) >= UnlockCountdown.Required;
    }

    public Task ConsumedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task AbandonedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
