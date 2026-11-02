using System.Runtime.Versioning;
using FocusTool.Contracts.Insight;
using FocusTool.Enforcement.Browser;
using FocusTool.Core.Storage;
using FocusTool.Time;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FocusTool.Enforcement.Windows;

/// <summary>What the loop is allowed to do.</summary>
public enum EnforcementMode
{
    /// <summary>Nothing at all. The default, so running the service changes nothing.</summary>
    Off = 0,

    /// <summary>
    /// Work out every decision and report it, touching nothing.
    /// </summary>
    /// <remarks>
    /// How a trial on a real machine starts. The log says what would be blocked and
    /// what would be closed, so the behaviour can be judged before anything happens.
    /// </remarks>
    DryRun = 1,

    /// <summary>Write the policy and act.</summary>
    Enforce = 2
}

/// <summary>How the enforcement loop is tuned. Defaults match the brief's agreed numbers.</summary>
public sealed record EnforcementOptions
{
    /// <summary>
    /// Master switch. Off by default, so the service never writes browser policy or
    /// terminates a process unless enforcement is deliberately turned on. This is what
    /// makes it safe to run the service on the development machine.
    /// </summary>
    public EnforcementMode Mode { get; init; } = EnforcementMode.Off;

    /// <summary>
    /// Whether processes may be terminated: blocked applications and unmanaged
    /// browsers such as Chrome.
    /// </summary>
    /// <remarks>
    /// Separate from the mode, and off during a trial on a machine in daily use,
    /// because closing a browser loses open tabs and unsaved work. Blocking still
    /// applies to Edge; Chrome simply is not closed.
    /// </remarks>
    public bool TerminateProcesses { get; init; }

    /// <summary>
    /// Undo the browser policy when the service stops.
    /// </summary>
    /// <remarks>
    /// The safety catch for a trial: closing the window puts the browser back. It is
    /// off for a real install, where policy surviving a stopped service is the point.
    /// </remarks>
    public bool RevertPolicyOnShutdown { get; init; }

    /// <summary>
    /// Stop enforcing, and undo the policy, after this long. Null to never.
    /// </summary>
    /// <remarks>
    /// The other safety catch for a trial. Measured on the monotonic clock, so it
    /// cannot be extended by moving the system clock, and it means a trial can never
    /// strand the machine: leave it alone and it lets go by itself.
    /// </remarks>
    public TimeSpan? AutoRevertAfter { get; init; }

    /// <summary>
    /// Whether a missing extension locks the browser to its extensions page.
    /// </summary>
    /// <remarks>
    /// On for a real install: it is what makes an extension that cannot be locked in
    /// place pointless to remove. Off by default for a trial, so a browser does not
    /// lock itself before the extension has been loaded for the first time.
    /// </remarks>
    public bool LockBrowserWithoutExtension { get; init; }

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
    private readonly IPolicyRegistry _registry;
    private readonly IMonotonicClock _monotonic;
    private readonly IRuleStore _rules;
    private readonly ITrustedClock _clock;
    private readonly ScheduleClock _schedule;
    private readonly IInsightSink _insight;
    private readonly EnforcementOptions _options;
    private readonly ILogger<EnforcementLoop> _logger;

    /// <summary>Whether the previous cycle fell back to the machine clock.</summary>
    private bool _wasOnSystemClock;

    private long _startedTicks;
    private readonly IBreakGate? _breaks;
    private readonly EnforcementSwitch? _switch;
    private readonly IFocusGate? _focus;
    private string _lastDryRunSummary = string.Empty;

    /// <summary>Whether policy has been taken off since blocking was switched off.</summary>
    private bool _releasedBySwitch;

    public EnforcementLoop(
        EnforcementReconciler reconciler,
        IPolicyRegistry registry,
        IMonotonicClock monotonic,
        IRuleStore rules,
        ITrustedClock clock,
        ScheduleClock schedule,
        IInsightSink insight,
        EnforcementOptions options,
        ILogger<EnforcementLoop> logger,
        IBreakGate? breaks = null,
        EnforcementSwitch? enforcementSwitch = null,
        IFocusGate? focus = null)
    {
        _focus = focus;
        _breaks = breaks;
        _switch = enforcementSwitch;
        _reconciler = reconciler;
        _registry = registry;
        _monotonic = monotonic;
        _rules = rules;
        _clock = clock;
        _schedule = schedule;
        _insight = insight;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_options.Mode == EnforcementMode.Off)
        {
            _logger.LogWarning(
                "Enforcement is off (FocusTool:Enforcement:Mode is Off). The service is running but will not "
                + "block sites or close anything. Set it to DryRun to see what it would do, or Enforce to act.");
            return;
        }

        _startedTicks = _monotonic.Ticks;

        if (_options.Mode == EnforcementMode.DryRun)
        {
            _logger.LogWarning(
                "Enforcement is in DRY RUN. Nothing is written to the browser and nothing is closed; every "
                + "cycle reports what would happen. Cycle {Cycle}.", _options.Cycle);
        }
        else
        {
            _logger.LogWarning(
                "Enforcement is ON. Cycle {Cycle}. Processes closed: {Terminate}. Browser locked without the "
                + "extension: {Lock}. Policy undone on shutdown: {Revert}. Automatically released after: {AutoRevert}.",
                _options.Cycle,
                _options.TerminateProcesses,
                _options.LockBrowserWithoutExtension,
                _options.RevertPolicyOnShutdown,
                _options.AutoRevertAfter?.ToString() ?? "never");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var next = await RunCycleAsync(stoppingToken).ConfigureAwait(false);

            // Flipping the switch wakes the loop, so blocking starts or lets go at once
            // rather than up to a cycle later.
            // A focus session starting does the same.
            var wakers = new List<Task> { Task.Delay(next, stoppingToken) };
            if (_switch is not null) wakers.Add(_switch.Changed);
            if (_focus is not null) wakers.Add(_focus.Changed);
            await Task.WhenAny(wakers).ConfigureAwait(false);

            if (stoppingToken.IsCancellationRequested) return;
        }
    }

    /// <summary>
    /// Undoes every policy value this tool writes.
    /// </summary>
    /// <remarks>
    /// Only the values it writes, so anything else under the browser's policy root is
    /// left alone. Safe to call when nothing was ever written. With
    /// <paramref name="releaseExtension"/>, the store extension is uninstalled too.
    /// </remarks>
    private void RevertPolicy(string why, bool releaseExtension = true)
    {
        foreach (var browser in ManagedBrowser.All)
        {
            try
            {
                PolicyRelease.Release(_registry, browser, releaseExtension);
                _logger.LogWarning("{Browser} policy removed ({Why}). The browser is back to its own settings.",
                    browser.Name, why);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Could not remove {Browser} policy ({Why}). Run tools/trial/Remove-Trial.ps1 as administrator.",
                    browser.Name, why);
            }
        }
    }

    /// <summary>Stops enforcing and lets go, so a trial can never strand the machine.</summary>
    private bool AutoRevertDue()
    {
        if (_options.AutoRevertAfter is not { } limit || _options.Mode != EnforcementMode.Enforce) return false;

        var elapsed = TimeSpan.FromTicks(Math.Max(0, _monotonic.Ticks - _startedTicks));
        return elapsed >= limit;
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_options.RevertPolicyOnShutdown && _options.Mode == EnforcementMode.Enforce)
        {
            RevertPolicy("the service is stopping");
        }

        await base.StopAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs one cycle and returns how long to wait before the next.</summary>
    private async Task<TimeSpan> RunCycleAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (AutoRevertDue())
            {
                RevertPolicy($"the {_options.AutoRevertAfter} trial period ended");
                _logger.LogWarning("Enforcement has released this machine. Restart the service to enforce again.");

                // Stay running so the app keeps working; simply stop enforcing.
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            }

            if (_switch is { Switchable: true, Enabled: false })
            {
                // Switched off: take off everything this tool wrote, once, and then do
                // nothing until it is switched back on.
                if (!_releasedBySwitch)
                {
                    // The extension stays installed, so switching back on is immediate.
                    RevertPolicy("blocking was switched off", releaseExtension: false);
                    _releasedBySwitch = true;
                }

                return _options.Cycle;
            }

            _releasedBySwitch = false;

            var snapshot = await _rules.LoadAsync(cancellationToken).ConfigureAwait(false);

            // A break lifts everything but the permanent tier, here before the plan is
            // computed, so policy, processes and the next wake all see the same rules.
            var rules = _breaks is not null && await _breaks.IsBreakActiveAsync(cancellationToken).ConfigureAwait(false)
                ? Core.Breaks.BreakEffect.Lift(snapshot.Rules)
                : snapshot.Rules;
            var trustedNow = _clock.TryGetNowUtc();
            var schedule = _schedule.Now();

            // A focus session's blocks go on after the break lift, so a break does not
            // lift a focus session.
            if (_focus is not null) rules = _focus.Apply(rules, schedule.Utc);

            await ReportClockRecoveryAsync(schedule, trustedNow, cancellationToken).ConfigureAwait(false);

            var behaviour = _options.Mode == EnforcementMode.DryRun
                ? EnforcementBehaviour.DryRun
                : new EnforcementBehaviour(
                    WritePolicy: true,
                    TerminateProcesses: _options.TerminateProcesses,
                    LockBrowserWithoutExtension: _options.LockBrowserWithoutExtension);

            var outcome = await _reconciler
                .ReconcileAsync(rules, schedule, trustedNow, cancellationToken, behaviour)
                .ConfigureAwait(false);

            if (_options.Mode == EnforcementMode.DryRun) ReportDryRun(outcome);

            return NextWake(rules, schedule);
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

    /// <summary>Says what a dry run would have done, and only when it changes.</summary>
    private void ReportDryRun(ReconcileOutcome outcome)
    {
        var summary =
            $"extension=[{string.Join(", ", outcome.PresenceByBrowser.Select(p => $"{p.Key} {p.Value}"))}]; " +
            $"policyWouldChange={outcome.BrowsersRepaired > 0}; " +
            $"wouldCloseApps={outcome.ProcessesTerminated}; wouldCloseBrowsers={outcome.UnmanagedBrowsersTerminated}; " +
            $"blockedSites=[{string.Join(", ", outcome.Plan.BlockedWebsites)}]; " +
            $"blockedApps=[{string.Join(", ", outcome.Plan.BlockedProcesses)}]";

        if (summary == _lastDryRunSummary) return;
        _lastDryRunSummary = summary;

        _logger.LogWarning("DRY RUN would: {Summary}", summary);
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

        // A focus block ending is a change too, and not one the rules know about.
        if (_focus?.ActiveUntilUtc(schedule.Utc) is { } focusEnds && focusEnds - schedule.Utc < cycle)
        {
            cycle = focusEnds - schedule.Utc;
        }

        var boundary = EnforcementPlan.NextChange(rules, localNow);
        if (boundary is null) return cycle < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : cycle;

        var until = boundary.Value - localNow;

        // Never shorter than a second, never longer than a cycle. A boundary inside
        // the next cycle pulls the wake forward to land right on it.
        if (until < TimeSpan.FromSeconds(1)) return TimeSpan.FromSeconds(1);
        return until < cycle ? until : cycle;
    }
}
