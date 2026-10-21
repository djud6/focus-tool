using FocusTool.Core.Breaks;
using FocusTool.Core.Storage;
using FocusTool.Time;

namespace FocusTool.Api.Enforcement;

/// <summary>
/// Serves a rule change the next morning: 06:00 on the date after the request, once
/// at least six hours have also passed on the machine's own timer.
/// </summary>
/// <remarks>
/// Replaces the seven-day wait and the remote store behind it (planning-brief-v3.md).
/// A week punished a legitimate change as hard as an impulse; sleeping on it removes
/// the 3pm "just move the window to start now" without that cost.
///
/// The morning is wall-clock, because "tomorrow at six" means the local calendar.
/// The six hours are on the timer that counts through sleep and cannot be set, so
/// moving the clock forward to the morning does not serve the wait on its own. A
/// restart only undercounts the timer, which makes the wait longer, never shorter;
/// trusted time tops it back up when the network is there, as with uninstall.
///
/// A request opened under an earlier authority, with no wait of its own here, is
/// given one from the moment it is first seen, so upgrading moves old seven-day
/// requests onto the new rule rather than stranding them.
/// </remarks>
public sealed class MorningUnlockAuthority : IUnlockAuthority
{
    private readonly IUnlockWaitStore _waits;
    private readonly IUnlockRequestStore _requests;
    private readonly IMonotonicClock _monotonic;
    private readonly ITrustedClock _trusted;
    private readonly IScheduleClock _schedule;

    public MorningUnlockAuthority(
        IUnlockWaitStore waits,
        IUnlockRequestStore requests,
        IMonotonicClock monotonic,
        ITrustedClock trusted,
        IScheduleClock schedule)
    {
        _waits = waits ?? throw new ArgumentNullException(nameof(waits));
        _requests = requests ?? throw new ArgumentNullException(nameof(requests));
        _monotonic = monotonic ?? throw new ArgumentNullException(nameof(monotonic));
        _trusted = trusted ?? throw new ArgumentNullException(nameof(trusted));
        _schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
    }

    public async Task OpenedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await StartAsync(request.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PendingUnlockRequest> RefreshAsync(
        PendingUnlockRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var wait = await AdvanceAsync(request.Id, cancellationToken).ConfigureAwait(false);

        // For display: time served on the machine's timer, and a non-null credit time,
        // which is how the API says the countdown is running. Under this rule it always is.
        var updated = request with
        {
            ElapsedSeconds = (long)TimeSpan.FromTicks(wait.Timer.ElapsedTicks).TotalSeconds,
            LastCreditedTrustedUtc = _schedule.Now().Utc,
            RequestedAtTrustedUtc = request.RequestedAtTrustedUtc
        };

        await _requests.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task<bool> IsServedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var wait = await AdvanceAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return IsServed(wait, LocalNow());
    }

    /// <summary>When the request's change applies, for the API to state.</summary>
    public async Task<DateTime?> EffectiveAtLocalAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        (await _waits.LoadAsync(requestId, cancellationToken).ConfigureAwait(false))?.EffectiveAtLocal;

    public Task ConsumedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default) =>
        _waits.DeleteAsync(request.Id, cancellationToken);

    public Task AbandonedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default) =>
        _waits.DeleteAsync(request.Id, cancellationToken);

    public static bool IsServed(UnlockWaitRecord wait, DateTime localNow) =>
        TimeSpan.FromTicks(wait.Timer.ElapsedTicks) >= NextMorning.AtLeast && localNow >= wait.EffectiveAtLocal;

    private async Task<UnlockWaitRecord> StartAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var timer = MachineWaitTimer.Start(_monotonic.Ticks, _trusted.TryGetNowUtc());
        var wait = new UnlockWaitRecord(requestId, NextMorning.After(LocalNow()), ToRecord(timer));

        await _waits.SaveAsync(wait, cancellationToken).ConfigureAwait(false);
        return wait;
    }

    private async Task<UnlockWaitRecord> AdvanceAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var wait = await _waits.LoadAsync(requestId, cancellationToken).ConfigureAwait(false);
        if (wait is null) return await StartAsync(requestId, cancellationToken).ConfigureAwait(false);

        var timer = FromRecord(wait.Timer).Advance(_monotonic.Ticks, _trusted.TryGetNowUtc()).Timer;
        var advanced = wait with { Timer = ToRecord(timer) };

        await _waits.SaveAsync(advanced, cancellationToken).ConfigureAwait(false);
        return advanced;
    }

    private DateTime LocalNow() => _schedule.Now().Utc.ToLocalTime().DateTime;

    private static MachineWaitTimer FromRecord(WaitTimerRecord record) => new()
    {
        Elapsed = TimeSpan.FromTicks(record.ElapsedTicks),
        LastMonotonicTicks = record.LastMonotonicTicks,
        LastTrustedUtc = record.LastTrustedUtc,
        ElapsedAtLastTrusted = TimeSpan.FromTicks(record.ElapsedTicksAtLastTrusted)
    };

    private static WaitTimerRecord ToRecord(MachineWaitTimer timer) => new(
        timer.Elapsed.Ticks,
        timer.LastMonotonicTicks,
        timer.LastTrustedUtc,
        timer.ElapsedAtLastTrusted.Ticks);
}
