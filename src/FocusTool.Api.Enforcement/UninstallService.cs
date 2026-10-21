using FocusTool.Contracts.Insight;
using FocusTool.Core.Storage;
using FocusTool.Enforcement;
using FocusTool.Time;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FocusTool.Api.Enforcement;

public enum UninstallState
{
    /// <summary>No request open.</summary>
    None = 0,

    /// <summary>The day is still running.</summary>
    Waiting = 1,

    /// <summary>Served. The uninstaller may run until the ready window lapses.</summary>
    Ready = 2
}

public sealed record UninstallStatus(
    UninstallState State,
    TimeSpan Elapsed,
    TimeSpan Required,
    TimeSpan? ReadyWindowRemaining,
    DateTimeOffset? RequestedAtTrustedUtc,
    bool TimeConfirmedOnline);

/// <summary>
/// The uninstall request and its one-day wait (planning-brief-v3.md).
/// </summary>
/// <remarks>
/// Uninstalling removes everything at once: every rule, the permanent adult
/// blocks, the extension and the services. So it goes through a wait like any
/// other loosening, and the commitment code plays no part.
///
/// The wait runs on <see cref="MachineWaitTimer"/> rather than the remote store,
/// so it progresses with no internet, and it still cannot be finished early by
/// moving the Windows clock, because nothing here reads it. See that type for
/// how offline, sleep, reboots and trusted time are each handled.
///
/// Once served, the uninstall stays available for <see cref="ReadyWindow"/> of
/// the same timer and then lapses, so a finished wait does not leave the door
/// open indefinitely. Requesting again starts a fresh day. Cancelling is
/// always allowed and immediate.
/// </remarks>
public sealed class UninstallService
{
    public static readonly TimeSpan Required = TimeSpan.FromDays(1);

    public static readonly TimeSpan ReadyWindow = TimeSpan.FromHours(24);

    private readonly IUninstallStore _store;
    private readonly IMonotonicClock _monotonic;
    private readonly ITrustedClock _trusted;
    private readonly IInsightSink _insight;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public UninstallService(IUninstallStore store, IMonotonicClock monotonic, ITrustedClock trusted, IInsightSink insight)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _monotonic = monotonic ?? throw new ArgumentNullException(nameof(monotonic));
        _trusted = trusted ?? throw new ArgumentNullException(nameof(trusted));
        _insight = insight ?? throw new ArgumentNullException(nameof(insight));
    }

    /// <summary>Opens a request. An open one is returned as it is, never restarted.</summary>
    public async Task<UninstallStatus> RequestAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var existing = await AdvanceLockedAsync(cancellationToken).ConfigureAwait(false);
            if (existing.State != UninstallState.None) return existing;

            var now = _trusted.TryGetNowUtc();
            var timer = MachineWaitTimer.Start(_monotonic.Ticks, now);
            var record = ToRecord(Guid.NewGuid(), now, timer);

            await _store.SaveAsync(record, cancellationToken).ConfigureAwait(false);
            await RecordAsync(EnforcementInsightKinds.UninstallRequested, now, cancellationToken).ConfigureAwait(false);

            return StatusOf(record, timer);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Cancels any open request. Always allowed, because it only keeps things locked.</summary>
    public async Task AbandonAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await _store.LoadAsync(cancellationToken).ConfigureAwait(false) is null) return;

            await _store.ClearAsync(cancellationToken).ConfigureAwait(false);
            await RecordAsync(EnforcementInsightKinds.UninstallAbandoned, _trusted.TryGetNowUtc(), cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Credits elapsed time, saves it, and returns where the request stands.</summary>
    public async Task<UninstallStatus> AdvanceAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await AdvanceLockedAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<UninstallStatus> AdvanceLockedAsync(CancellationToken cancellationToken)
    {
        var record = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (record is null) return None;

        var before = TimeSpan.FromTicks(record.ElapsedTicks);
        var now = _trusted.TryGetNowUtc();
        var advance = FromRecord(record).Advance(_monotonic.Ticks, now);
        var timer = advance.Timer;

        if (advance.TopUpCapped)
        {
            await RecordAsync(EnforcementInsightKinds.UninstallWaitCreditCapped, now, cancellationToken).ConfigureAwait(false);
        }

        if (timer.Elapsed >= Required + ReadyWindow)
        {
            await _store.ClearAsync(cancellationToken).ConfigureAwait(false);
            await RecordAsync(EnforcementInsightKinds.UninstallWindowLapsed, now, cancellationToken).ConfigureAwait(false);
            return None;
        }

        var updated = ToRecord(record.Id, record.RequestedAtTrustedUtc, timer);
        await _store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);

        if (before < Required && timer.Elapsed >= Required)
        {
            await RecordAsync(EnforcementInsightKinds.UninstallWaitServed, now, cancellationToken).ConfigureAwait(false);
        }

        return StatusOf(updated, timer);
    }

    private UninstallStatus StatusOf(UninstallRecord record, MachineWaitTimer timer)
    {
        var ready = timer.Elapsed >= Required;
        return new UninstallStatus(
            ready ? UninstallState.Ready : UninstallState.Waiting,
            timer.Elapsed < Required ? timer.Elapsed : Required,
            Required,
            ready ? Required + ReadyWindow - timer.Elapsed : null,
            record.RequestedAtTrustedUtc,
            _trusted.TryGetNowUtc() is not null);
    }

    private UninstallStatus None => new(UninstallState.None, TimeSpan.Zero, Required, null, null, _trusted.TryGetNowUtc() is not null);

    private static MachineWaitTimer FromRecord(UninstallRecord record) => new()
    {
        Elapsed = TimeSpan.FromTicks(record.ElapsedTicks),
        LastMonotonicTicks = record.LastMonotonicTicks,
        LastTrustedUtc = record.LastTrustedUtc,
        ElapsedAtLastTrusted = TimeSpan.FromTicks(record.ElapsedTicksAtLastTrusted)
    };

    private static UninstallRecord ToRecord(Guid id, DateTimeOffset? requestedAt, MachineWaitTimer timer) => new(
        id,
        requestedAt,
        timer.Elapsed.Ticks,
        timer.LastMonotonicTicks,
        timer.LastTrustedUtc,
        timer.ElapsedAtLastTrusted.Ticks);

    private async Task RecordAsync(string kind, DateTimeOffset? trustedNow, CancellationToken cancellationToken)
    {
        // Recorded only with an honest timestamp, like every other enforcement event.
        if (trustedNow is not { } at) return;

        await _insight.RecordAsync(
            new InsightEvent(Guid.NewGuid(), at, EnforcementInsightKinds.Category, kind, new Dictionary<string, string>()),
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Credits the uninstall wait every minute, so it keeps counting while nobody has
/// the app open, and so a crash loses at most a minute of monotonic credit.
/// </summary>
public sealed class UninstallTicker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly UninstallService _service;
    private readonly ILogger<UninstallTicker> _logger;

    public UninstallTicker(UninstallService service, ILogger<UninstallTicker> logger)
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
                await _service.AdvanceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Crediting the uninstall wait failed. Retrying next minute.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
