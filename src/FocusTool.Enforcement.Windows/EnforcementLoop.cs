using System.Runtime.Versioning;
using FocusTool.Contracts.Insight;
using FocusTool.Core.Storage;
using FocusTool.Time;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FocusTool.Enforcement.Windows;

/// <summary>How the enforcement loop is tuned. Defaults match the brief's agreed numbers.</summary>
public sealed record EnforcementOptions
{
    /// <summary>
    /// Master switch. Off by default, so the service never writes browser policy or
    /// terminates a process unless enforcement is deliberately turned on. This is what
    /// makes it safe to run the service on the development machine.
    /// </summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// How often to reassert enforcement. Ten seconds is the reconciliation cycle the
    /// brief settles on: a manually edited policy key or hosts entry is reverted within
    /// one cycle.
    /// </summary>
    public TimeSpan Cycle { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How far the machine clock may be from trusted time before it is recorded as a
    /// clock change rather than ordinary drift. Two minutes comfortably clears the
    /// error of a machine that has simply been asleep.
    /// </summary>
    public TimeSpan DriftTolerance { get; init; } = TimeSpan.FromMinutes(2);
}

/// <summary>
/// Runs the reconciler on a cycle, and wakes early for a window boundary.
/// </summary>
/// <remarks>
/// The loop recomputes the whole plan every cycle and reasserts it, so correction
/// needs no special path and no restart. That is what makes trusted time
/// authoritative in practice: while offline after a reboot, schedules run on the
/// machine own clock, and the moment real time is available again the next cycle
/// judges the same windows against it. A window the system clock wrongly held open
/// is closed within one cycle, and closing is a tightening, so it applies at once.
///
/// When trusted time returns after a stretch on the system clock, the loop measures
/// how far the machine clock actually was from real time and records it. That turns
/// "the fallback was used", which is ordinary after an offline reboot, into "the
/// clock was four hours ahead", which is the thing actually worth seeing.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class EnforcementLoop : BackgroundService
{
    private readonly EnforcementReconciler _reconciler;
    private readonly IRuleStore _rules;
    private readonly ITrustedClock _clock;
    private readonly ScheduleClock _schedule;
    private readonly IInsightSink _insight;
    private readonly EnforcementOptions _options;
    private readonly ILogger<EnforcementLoop> _logger;

    /// <summary>Whether the previous cycle fell back to the machine clock.</summary>
    private bool _wasOnSystemClock;

    public EnforcementLoop(
        EnforcementReconciler reconciler,
        IRuleStore rules,
        ITrustedClock clock,
        ScheduleClock schedule,
        IInsightSink insight,
        EnforcementOptions options,
        ILogger<EnforcementLoop> logger)
    {
        _reconciler = reconciler;
        _rules = rules;
        _clock = clock;
        _schedule = schedule;
        _insight = insight;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogWarning(
                "Enforcement is disabled (FocusTool:Enforcement:Enabled is not true). The service is running "
                + "but will not block sites or terminate processes. Enable it only in the test VM or on a "
                + "machine you intend to lock down.");
            return;
        }

        _logger.LogInformation("Enforcement loop started, cycle {Cycle}.", _options.Cycle);

        while (!stoppingToken.IsCancellationRequested)
        {
            var next = await RunCycleAsync(stoppingToken).ConfigureAwait(false);

            try
            {
                await Task.Delay(next, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>Runs one cycle and returns how long to wait before the next.</summary>
    private async Task<TimeSpan> RunCycleAsync(CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await _rules.LoadAsync(cancellationToken).ConfigureAwait(false);
            var trustedNow = _clock.TryGetNowUtc();
            var schedule = _schedule.Now();

            await ReportClockRecoveryAsync(schedule, trustedNow, cancellationToken).ConfigureAwait(false);

            await _reconciler.ReconcileAsync(snapshot.Rules, schedule, trustedNow, cancellationToken)
                .ConfigureAwait(false);

            return NextWake(snapshot.Rules, schedule);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // One bad cycle must never stop the loop; a stalled loop is a machine that
            // has quietly stopped enforcing. Retry on the normal cycle.
            _logger.LogError(ex, "An enforcement cycle failed. Retrying next cycle.");
            return _options.Cycle;
        }
    }

    /// <summary>
    /// Notices trusted time coming back, and records how wrong the machine clock was
    /// while it was gone.
    /// </summary>
    private async Task ReportClockRecoveryAsync(
        ScheduleReading schedule,
        DateTimeOffset? trustedNow,
        CancellationToken cancellationToken)
    {
        if (!schedule.FromTrustedSource)
        {
            _wasOnSystemClock = true;
            return;
        }

        if (!_wasOnSystemClock || trustedNow is not { } trusted) return;

        _wasOnSystemClock = false;

        var drift = _schedule.DriftFrom(trusted);

        if (drift.Duration() <= _options.DriftTolerance)
        {
            _logger.LogInformation("Trusted time recovered. The machine clock was accurate.");
            return;
        }

        _logger.LogWarning(
            "Trusted time recovered. The machine clock was {Drift} from real time while schedules ran on it.",
            drift);

        await _insight.RecordAsync(
            new InsightEvent(
                Guid.NewGuid(),
                trusted,
                EnforcementInsightKinds.Category,
                EnforcementInsightKinds.SystemClockSet,
                new Dictionary<string, string>
                {
                    ["driftSeconds"] = ((long)drift.TotalSeconds).ToString(),
                    ["while"] = "schedules ran on the machine clock"
                }),
            cancellationToken).ConfigureAwait(false);
    }

    private TimeSpan NextWake(Core.Rules.RuleSet rules, ScheduleReading schedule)
    {
        var cycle = _options.Cycle;
        var localNow = schedule.Utc.ToLocalTime().DateTime;

        var boundary = EnforcementPlan.NextChange(rules, localNow);
        if (boundary is null) return cycle;

        var until = boundary.Value - localNow;

        // Never shorter than a second, never longer than a cycle. A boundary inside
        // the next cycle pulls the wake forward to land right on it.
        if (until < TimeSpan.FromSeconds(1)) return TimeSpan.FromSeconds(1);
        return until < cycle ? until : cycle;
    }
}
