using System.Collections.Immutable;
using FocusTool.Contracts.Insight;
using FocusTool.Core.Breaks;
using FocusTool.Core.Storage;
using FocusTool.Enforcement;
using FocusTool.Time;

namespace FocusTool.Api.Enforcement;

public enum BreakState
{
    Idle = 0,
    Waiting = 1,
    Active = 2
}

public sealed record BreakStatus(
    BreakState State,
    bool Planned,
    string? Reason,
    TimeSpan? WaitRemaining,
    TimeSpan? Remaining,
    int TakenInLastSevenDays,
    int? NextWaitMinutes,
    DateTime? NextWaitUntilLocal,
    DateTime EarliestPlannedStartLocal,
    BreakSettings Settings,
    BreakSettings? PendingSettings,
    DateTime? PendingSettingsEffectiveAtLocal);

public abstract record BreakRequestResult
{
    public sealed record Accepted(BreakStatus Status) : BreakRequestResult;

    public sealed record Invalid(string Problem) : BreakRequestResult;

    public sealed record Busy : BreakRequestResult;
}

public abstract record PlannedBreakResult
{
    public sealed record Booked(PlannedBreakRecord Break) : PlannedBreakResult;

    public sealed record Invalid(string Problem) : PlannedBreakResult;
}

public abstract record BreakSettingsResult
{
    public sealed record Applied : BreakSettingsResult;

    public sealed record Pending(DateTime EffectiveAtLocal) : BreakSettingsResult;

    public sealed record Invalid(string Problem) : BreakSettingsResult;
}

/// <summary>
/// Breaks: a fixed time with scheduled and blocked rules lifted, which ends on its own.
/// </summary>
/// <remarks>
/// The point of a break is that it ends. An intended half hour that becomes the
/// evening is the failure this exists to stop, so the end does not depend on anyone
/// choosing to come back. See planning-brief-v3.md.
///
/// <b>Two clocks, chosen by which way an error would cut.</b> Waits and breaks run on
/// the machine's own timer, which counts through sleep and cannot be set. A wait that
/// undercounts only runs long, which is safe, so a wait carries on across a restart
/// and is topped up from trusted time like the uninstall wait. A break that
/// undercounts would run long, which is not, so a restart ends a running break.
///
/// Planned breaks and the next-morning boundary are wall-clock, like schedules,
/// because "Saturday" and "06:00" mean the local calendar. The next-morning wait
/// also needs six hours on the machine's timer, so moving the clock forward does
/// not finish it.
/// </remarks>
public sealed class BreakService : IBreakGate
{
    public static readonly TimeSpan CountWindow = TimeSpan.FromDays(7);

    public static readonly TimeSpan MaxPlannedLength = TimeSpan.FromHours(24);

    public const int MaxReasonLength = 500;

    private readonly IBreakStore _store;
    private readonly IMonotonicClock _monotonic;
    private readonly ITrustedClock _trusted;
    private readonly IScheduleClock _schedule;
    private readonly IInsightSink _insight;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public BreakService(
        IBreakStore store,
        IMonotonicClock monotonic,
        ITrustedClock trusted,
        IScheduleClock schedule,
        IInsightSink insight)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _monotonic = monotonic ?? throw new ArgumentNullException(nameof(monotonic));
        _trusted = trusted ?? throw new ArgumentNullException(nameof(trusted));
        _schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
        _insight = insight ?? throw new ArgumentNullException(nameof(insight));
    }

    public async Task<bool> IsBreakActiveAsync(CancellationToken cancellationToken = default)
    {
        var status = await GetAsync(cancellationToken).ConfigureAwait(false);
        return status.State == BreakState.Active;
    }

    public Task<BreakStatus> GetAsync(CancellationToken cancellationToken = default) =>
        WithStateAsync((record, now) => Task.FromResult((record, StatusOf(record, now))), cancellationToken);

    /// <summary>Asks for a break. Only while none is waiting or running.</summary>
    public Task<BreakRequestResult> RequestAsync(string? reason, int? minutes, CancellationToken cancellationToken = default) =>
        WithStateAsync<BreakRequestResult>(async (record, now) =>
        {
            reason = reason?.Trim();
            if (string.IsNullOrEmpty(reason) || reason.Length > MaxReasonLength)
            {
                return (record, new BreakRequestResult.Invalid($"Give a reason, up to {MaxReasonLength} characters."));
            }

            if (minutes is { } m && (m < 1 || m > record.Settings.LengthMinutes))
            {
                return (record, new BreakRequestResult.Invalid(
                    $"A break can be shorter than {record.Settings.LengthMinutes} minutes, never longer."));
            }

            if (record.Current is not null || RunningPlanned(record, now) is not null)
            {
                return (record, new BreakRequestResult.Busy());
            }

            var wait = record.Settings.WaitFor(record.TakenUtc.Length);
            var current = new CurrentBreakRecord(
                Guid.NewGuid(),
                reason,
                minutes ?? record.Settings.LengthMinutes,
                BreakPhase.Waiting,
                wait,
                wait is null ? NextMorning.After(now.Local) : null,
                ToRecord(MachineWaitTimer.Start(now.Ticks, now.Trusted)),
                0);

            await RecordAsync(EnforcementInsightKinds.BreakRequested, now, cancellationToken, reason).ConfigureAwait(false);

            // A zero wait starts the break now rather than a cycle from now.
            record = await AdvanceAsync(record with { Current = current }, now, cancellationToken).ConfigureAwait(false);
            return (record, new BreakRequestResult.Accepted(StatusOf(record, now)));
        }, cancellationToken);

    /// <summary>Cancels the wait, or ends the break early. Always allowed: both only put rules back.</summary>
    public Task CancelCurrentAsync(CancellationToken cancellationToken = default) =>
        WithStateAsync<bool>(async (record, now) =>
        {
            if (record.Current is { } current)
            {
                await RecordAsync(
                        current.Phase == BreakPhase.Waiting
                            ? EnforcementInsightKinds.BreakCancelledDuringWait
                            : EnforcementInsightKinds.BreakEndedEarly,
                        now,
                        cancellationToken)
                    .ConfigureAwait(false);

                return (record with { Current = null }, true);
            }

            if (RunningPlanned(record, now) is { } planned)
            {
                await RecordAsync(EnforcementInsightKinds.BreakEndedEarly, now, cancellationToken).ConfigureAwait(false);
                return (record with { Planned = record.Planned.Remove(planned) }, true);
            }

            return (record, false);
        }, cancellationToken);

    public Task<ImmutableArray<(PlannedBreakRecord Break, bool Running)>> GetPlannedAsync(
        CancellationToken cancellationToken = default) =>
        WithStateAsync((record, now) => Task.FromResult((
            record,
            record.Planned
                .OrderBy(p => p.StartLocal)
                .Select(p => (p, p.StartLocal <= now.Local && now.Local < p.EndLocal))
                .ToImmutableArray())), cancellationToken);

    /// <summary>
    /// Books a planned break. Free and uncounted, because booking it no sooner than
    /// the next morning is itself the wait.
    /// </summary>
    public Task<PlannedBreakResult> BookAsync(
        DateTime startLocal,
        DateTime endLocal,
        string? note,
        CancellationToken cancellationToken = default) =>
        WithStateAsync<PlannedBreakResult>(async (record, now) =>
        {
            note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

            if (endLocal <= startLocal)
            {
                return (record, new PlannedBreakResult.Invalid("A planned break ends after it starts."));
            }

            if (endLocal - startLocal > MaxPlannedLength)
            {
                return (record, new PlannedBreakResult.Invalid("A planned break lasts a day at most."));
            }

            var earliest = NextMorning.After(now.Local);
            if (startLocal < earliest)
            {
                return (record, new PlannedBreakResult.Invalid(
                    $"A planned break starts no sooner than the next morning, {earliest:yyyy-MM-dd HH:mm}."));
            }

            if (note is { Length: > MaxReasonLength })
            {
                return (record, new PlannedBreakResult.Invalid($"A note is up to {MaxReasonLength} characters."));
            }

            var booked = new PlannedBreakRecord(Guid.NewGuid(), startLocal, endLocal, note);
            await RecordAsync(EnforcementInsightKinds.PlannedBreakBooked, now, cancellationToken).ConfigureAwait(false);

            return (record with { Planned = record.Planned.Add(booked) }, new PlannedBreakResult.Booked(booked));
        }, cancellationToken);

    /// <summary>Cancels a planned break, or ends one that is running. Always allowed.</summary>
    public Task<bool> CancelPlannedAsync(Guid id, CancellationToken cancellationToken = default) =>
        WithStateAsync<bool>((record, now) =>
        {
            var match = record.Planned.FirstOrDefault(p => p.Id == id);
            return Task.FromResult(match is null
                ? (record, false)
                : (record with { Planned = record.Planned.Remove(match) }, true));
        }, cancellationToken);

    /// <summary>
    /// Changes the settings: at once when stricter everywhere, otherwise the next morning.
    /// A new change replaces a pending one and starts its own wait.
    /// </summary>
    public Task<BreakSettingsResult> ChangeSettingsAsync(
        BreakSettings proposed,
        CancellationToken cancellationToken = default) =>
        WithStateAsync<BreakSettingsResult>(async (record, now) =>
        {
            ArgumentNullException.ThrowIfNull(proposed);

            if (proposed.Problem() is { } problem) return (record, new BreakSettingsResult.Invalid(problem));

            if (proposed.IsNoLooserThan(record.Settings))
            {
                if (!proposed.Equals(record.Settings))
                {
                    await RecordAsync(EnforcementInsightKinds.BreakSettingsTightened, now, cancellationToken)
                        .ConfigureAwait(false);
                }

                return (record with { Settings = proposed, PendingSettings = null }, new BreakSettingsResult.Applied());
            }

            var effective = NextMorning.After(now.Local);
            var pending = new PendingBreakSettingsRecord(
                proposed,
                effective,
                ToRecord(MachineWaitTimer.Start(now.Ticks, now.Trusted)));

            await RecordAsync(EnforcementInsightKinds.BreakSettingsLoosenRequested, now, cancellationToken)
                .ConfigureAwait(false);

            return (record with { PendingSettings = pending }, new BreakSettingsResult.Pending(effective));
        }, cancellationToken);

    /// <summary>Loads, moves everything along to now, runs the action, and saves.</summary>
    private async Task<T> WithStateAsync<T>(
        Func<BreakRecord, Now, Task<(BreakRecord Record, T Result)>> action,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = ReadNow();
            var stored = await _store.LoadAsync(cancellationToken).ConfigureAwait(false) ?? BreakRecord.Initial;

            var record = await AdvanceAsync(stored, now, cancellationToken).ConfigureAwait(false);
            (record, var result) = await action(record, now).ConfigureAwait(false);

            if (!ReferenceEquals(record, stored)) await _store.SaveAsync(record, cancellationToken).ConfigureAwait(false);

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Moves waits, breaks, pending settings and the count along to now.</summary>
    private async Task<BreakRecord> AdvanceAsync(BreakRecord record, Now now, CancellationToken cancellationToken)
    {
        // The rolling count. Pruned on the schedule clock: moving the clock forward
        // empties it early, which is deliberate, multi-step, and recorded when trusted
        // time returns, as with schedules.
        var cutoff = now.Utc - CountWindow;
        if (record.TakenUtc.Any(t => t <= cutoff))
        {
            record = record with { TakenUtc = [.. record.TakenUtc.Where(t => t > cutoff)] };
        }

        var finished = record.Planned.Where(p => p.EndLocal <= now.Local).ToArray();
        if (finished.Length > 0) record = record with { Planned = record.Planned.RemoveRange(finished) };

        if (record.PendingSettings is { } pending)
        {
            var timer = FromRecord(pending.Timer).Advance(now.Ticks, now.Trusted).Timer;

            if (timer.Elapsed >= NextMorning.AtLeast && now.Local >= pending.EffectiveAtLocal)
            {
                record = record with { Settings = pending.Settings, PendingSettings = null };
                await RecordAsync(EnforcementInsightKinds.BreakSettingsLoosened, now, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                record = record with { PendingSettings = pending with { Timer = ToRecord(timer) } };
            }
        }

        if (record.Current is { Phase: BreakPhase.Waiting } waiting)
        {
            var timer = FromRecord(waiting.WaitTimer).Advance(now.Ticks, now.Trusted).Timer;

            var served = waiting.WaitMinutes is { } minutes
                ? timer.Elapsed >= TimeSpan.FromMinutes(minutes)
                : timer.Elapsed >= NextMorning.AtLeast && now.Local >= waiting.WaitUntilLocal;

            if (served)
            {
                record = record with
                {
                    Current = waiting with
                    {
                        Phase = BreakPhase.Active,
                        WaitTimer = ToRecord(timer),
                        ActiveSinceMonotonicTicks = now.Ticks
                    },
                    TakenUtc = record.TakenUtc.Add(now.Utc)
                };

                await RecordAsync(EnforcementInsightKinds.BreakStarted, now, cancellationToken, waiting.Reason)
                    .ConfigureAwait(false);
            }
            else
            {
                record = record with { Current = waiting with { WaitTimer = ToRecord(timer) } };
            }
        }

        if (record.Current is { Phase: BreakPhase.Active } active)
        {
            if (now.Ticks < active.ActiveSinceMonotonicTicks)
            {
                record = record with { Current = null };
                await RecordAsync(EnforcementInsightKinds.BreakEndedByRestart, now, cancellationToken).ConfigureAwait(false);
            }
            else if (ActiveRemaining(active, now) <= TimeSpan.Zero)
            {
                record = record with { Current = null };
                await RecordAsync(EnforcementInsightKinds.BreakEnded, now, cancellationToken).ConfigureAwait(false);
            }
        }

        return record;
    }

    private BreakStatus StatusOf(BreakRecord record, Now now)
    {
        var next = record.Settings.WaitFor(record.TakenUtc.Length);
        var planned = RunningPlanned(record, now);

        var (state, waitRemaining, remaining) = record.Current switch
        {
            { Phase: BreakPhase.Active } active => (BreakState.Active, (TimeSpan?)null, (TimeSpan?)ActiveRemaining(active, now)),
            { Phase: BreakPhase.Waiting } waiting => (BreakState.Waiting, WaitRemaining(waiting, now), null),
            _ when planned is not null => (BreakState.Active, null, planned.EndLocal - now.Local),
            _ => (BreakState.Idle, null, null)
        };

        return new BreakStatus(
            state,
            record.Current is null && planned is not null,
            record.Current?.Reason ?? planned?.Note,
            waitRemaining,
            remaining,
            record.TakenUtc.Length,
            next,
            next is null ? NextMorning.After(now.Local) : null,
            NextMorning.After(now.Local),
            record.Settings,
            record.PendingSettings?.Settings,
            record.PendingSettings?.EffectiveAtLocal);
    }

    private static TimeSpan ActiveRemaining(CurrentBreakRecord active, Now now) =>
        TimeSpan.FromMinutes(active.LengthMinutes) - TimeSpan.FromTicks(now.Ticks - active.ActiveSinceMonotonicTicks);

    private static TimeSpan WaitRemaining(CurrentBreakRecord waiting, Now now)
    {
        var elapsed = TimeSpan.FromTicks(waiting.WaitTimer.ElapsedTicks);

        if (waiting.WaitMinutes is { } minutes) return Positive(TimeSpan.FromMinutes(minutes) - elapsed);

        // Whichever of the two conditions lands later.
        var byClock = waiting.WaitUntilLocal is { } until ? until - now.Local : TimeSpan.Zero;
        var byTimer = NextMorning.AtLeast - elapsed;
        return Positive(byClock > byTimer ? byClock : byTimer);
    }

    private static TimeSpan Positive(TimeSpan value) => value < TimeSpan.Zero ? TimeSpan.Zero : value;

    private static PlannedBreakRecord? RunningPlanned(BreakRecord record, Now now) =>
        record.Planned.FirstOrDefault(p => p.StartLocal <= now.Local && now.Local < p.EndLocal);

    private Now ReadNow()
    {
        var reading = _schedule.Now();
        return new Now(reading.Utc, reading.Utc.ToLocalTime().DateTime, _monotonic.Ticks, _trusted.TryGetNowUtc());
    }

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

    /// <summary>
    /// Recorded on the schedule clock, so a break offline is still counted, as with
    /// blocked visits. The reason is the only tag, and only on the request and start.
    /// </summary>
    private async Task RecordAsync(string kind, Now now, CancellationToken cancellationToken, string? reason = null)
    {
        var tags = reason is null
            ? new Dictionary<string, string>()
            : new Dictionary<string, string> { ["reason"] = reason };

        await _insight.RecordAsync(
            new InsightEvent(Guid.NewGuid(), now.Utc, EnforcementInsightKinds.Category, kind, tags),
            cancellationToken).ConfigureAwait(false);
    }

    /// <param name="Utc">The schedule clock: trusted time, or the machine clock without it.</param>
    /// <param name="Local">The same instant as local wall-clock time.</param>
    /// <param name="Trusted">Trusted time alone, for topping up waits; null when unavailable.</param>
    private sealed record Now(DateTimeOffset Utc, DateTime Local, long Ticks, DateTimeOffset? Trusted);
}

/// <summary>
/// Moves breaks along every fifteen seconds, so a break starts and ends on time and
/// is recorded then, even with enforcement off and nobody looking at the app.
/// </summary>
public sealed class BreakTicker : Microsoft.Extensions.Hosting.BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    private readonly BreakService _service;
    private readonly Microsoft.Extensions.Logging.ILogger<BreakTicker> _logger;

    public BreakTicker(BreakService service, Microsoft.Extensions.Logging.ILogger<BreakTicker> logger)
    {
        _service = service;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _service.GetAsync(stoppingToken).ConfigureAwait(false);
                await Task.Delay(Interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                Microsoft.Extensions.Logging.LoggerExtensions.LogError(_logger, ex, "Moving breaks along failed. Retrying.");
                await Task.Delay(Interval, stoppingToken).ConfigureAwait(false);
            }
        }
    }
}
