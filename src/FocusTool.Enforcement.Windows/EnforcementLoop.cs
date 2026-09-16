using System.Runtime.Versioning;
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
}

/// <summary>
/// Runs the reconciler on a cycle, and wakes early for a window boundary.
/// </summary>
/// <remarks>
/// Two things drive a wake: the fixed cycle, so tampering is undone within ten
/// seconds, and the next schedule boundary, so a window opens or closes on the minute
/// rather than up to a cycle late. Whichever comes first wins.
///
/// The local time handed to the reconciler is derived from the trusted clock, not the
/// system clock, so moving the system clock cannot shift a window. The timezone is the
/// effective one; delayed adoption is not built yet, so for now it is the system zone.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class EnforcementLoop : BackgroundService
{
    private readonly EnforcementReconciler _reconciler;
    private readonly IRuleStore _rules;
    private readonly ITrustedClock _clock;
    private readonly EnforcementOptions _options;
    private readonly ILogger<EnforcementLoop> _logger;

    public EnforcementLoop(
        EnforcementReconciler reconciler,
        IRuleStore rules,
        ITrustedClock clock,
        EnforcementOptions options,
        ILogger<EnforcementLoop> logger)
    {
        _reconciler = reconciler;
        _rules = rules;
        _clock = clock;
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

            // The effective local time. When untrusted, the reconciler fails closed
            // and ignores this, so the system-clock fallback here is only ever used to
            // pick a wake interval, never to decide what is blocked.
            var localNow = (trustedNow?.ToLocalTime().DateTime) ?? DateTime.Now;

            await _reconciler.ReconcileAsync(snapshot.Rules, localNow, trustedNow, cancellationToken)
                .ConfigureAwait(false);

            return NextWake(snapshot.Rules, trustedNow, localNow);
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

    private TimeSpan NextWake(Core.Rules.RuleSet rules, DateTimeOffset? trustedNow, DateTime localNow)
    {
        var cycle = _options.Cycle;

        // Only trust a boundary wake when time is trusted; otherwise just cycle.
        if (trustedNow is null) return cycle;

        var boundary = EnforcementPlan.NextChange(rules, localNow);
        if (boundary is null) return cycle;

        var until = boundary.Value - localNow;

        // Never shorter than a second, never longer than a cycle. A boundary inside
        // the next cycle pulls the wake forward to land right on it.
        if (until < TimeSpan.FromSeconds(1)) return TimeSpan.FromSeconds(1);
        return until < cycle ? until : cycle;
    }
}
