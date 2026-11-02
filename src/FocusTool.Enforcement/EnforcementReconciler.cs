using FocusTool.Contracts.Insight;
using FocusTool.Core.Rules;
using FocusTool.Enforcement.Browser;
using FocusTool.Time;

namespace FocusTool.Enforcement;

/// <summary>What one reconciliation cycle did. Returned so it can be asserted in tests.</summary>
/// <summary>
/// How much of the plan is actually carried out.
/// </summary>
/// <remarks>
/// A dry run computes the same decisions and reports the same counts, but writes
/// no policy and terminates nothing. It is how a trial on a real machine starts:
/// you see exactly what would happen before anything happens.
/// </remarks>
/// <param name="LockBrowserWithoutExtension">
/// Whether a missing extension locks the browser to its extensions page. Always on
/// for a real install, and off by default for a trial, where the extension may not
/// be loaded yet and a locked browser would be a surprise rather than a defence.
/// </param>
public sealed record EnforcementBehaviour(
    bool WritePolicy = true,
    bool TerminateProcesses = true,
    bool LockBrowserWithoutExtension = true)
{
    public static EnforcementBehaviour Enforce { get; } = new();

    public static EnforcementBehaviour DryRun { get; } = new(WritePolicy: false, TerminateProcesses: false);
}

public sealed record ReconcileOutcome
{
    public required int BrowsersRepaired { get; init; }
    public required int ProcessesTerminated { get; init; }
    public required int UnmanagedBrowsersTerminated { get; init; }
    public required EnforcementPlan Plan { get; init; }
    /// <summary>Edge's extension presence, as reported before Chrome was managed.</summary>
    public required FocusTool.Enforcement.Browser.ExtensionPresence ExtensionPresence { get; init; }

    /// <summary>The extension's presence in each managed browser, keyed by browser name.</summary>
    public IReadOnlyDictionary<string, FocusTool.Enforcement.Browser.ExtensionPresence> PresenceByBrowser { get; init; } =
        new Dictionary<string, FocusTool.Enforcement.Browser.ExtensionPresence>();
}

/// <summary>
/// Brings the machine into line with the rules, once per cycle.
/// </summary>
/// <remarks>
/// The loop is deliberately dumb and repetitive. Every cycle it recomputes the plan
/// from scratch and reasserts it, rather than tracking what changed. Reasserting is
/// what makes tampering self-correcting: a deleted policy key or an edited value is
/// simply written back on the next pass, within one cycle, with no special case for
/// detecting the edit. It also means there is no drift between an internal model and
/// the machine, because there is no internal model.
///
/// Each corrective action is recorded to the Insight Log. A bypass that a running
/// service could not prevent, killing a browser a moment after it opened, still
/// leaves a mark, which is the point: the brief chose evidence over the pretence of
/// prevention.
///
/// Every operation is wrapped so one failure, a locked key or a process that exits
/// mid-kill, cannot abort the cycle and leave the rest of the machine unreconciled.
/// </remarks>
public sealed class EnforcementReconciler
{
    private readonly IPolicyRegistry _registry;
    private readonly IProcessController _processes;
    private readonly IBrowserClassifier _classifier;
    private readonly IInsightSink _insight;
    private readonly ExtensionLiveness _liveness;
    private readonly IExtensionInstallProbe _probe;
    private readonly Dictionary<string, ExtensionPresence> _lastPresence = new(StringComparer.Ordinal);

    public EnforcementReconciler(
        IPolicyRegistry registry,
        IProcessController processes,
        IBrowserClassifier classifier,
        IInsightSink insight,
        ExtensionLiveness liveness,
        IExtensionInstallProbe probe)
    {

        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));
        _classifier = classifier ?? throw new ArgumentNullException(nameof(classifier));
        _insight = insight ?? throw new ArgumentNullException(nameof(insight));
        _liveness = liveness ?? throw new ArgumentNullException(nameof(liveness));
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
    }

    /// <summary>
    /// Runs one cycle.
    /// </summary>
    /// <param name="trustedNow">
    /// The trusted instant, or null when time is not trusted. Restrictions are
    /// enforced either way; the parameter only decides whether the Insight Log gets
    /// an honest timestamp, so a cycle during a time outage still protects the
    /// machine but records nothing.
    /// </param>
    public async Task<ReconcileOutcome> ReconcileAsync(
        RuleSet rules,
        ScheduleReading schedule,
        DateTimeOffset? trustedNow,
        CancellationToken cancellationToken = default,
        EnforcementBehaviour? behaviour = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(schedule);

        behaviour ??= EnforcementBehaviour.Enforce;

        var plan = EnforcementPlan.For(rules, schedule.Utc.ToLocalTime().DateTime);

        // A schedule judged on the machine own clock is recorded every cycle it
        // happens. Recorded with that same clock and tagged as such, because the
        // alternative is recording nothing, which would make the fallback invisible
        // and defeat the reason it is allowed at all.
        if (!schedule.FromTrustedSource)
        {
            await _insight.RecordAsync(
                new InsightEvent(
                    Guid.NewGuid(),
                    schedule.Utc,
                    EnforcementInsightKinds.Category,
                    EnforcementInsightKinds.SystemClockUsedForSchedules,
                    new Dictionary<string, string> { ["timestampSource"] = "system" }),
                cancellationToken).ConfigureAwait(false);
        }

        // One listing serves both passes: which managed browsers are running decides
        // their lockdowns, and the same list is what gets terminated.
        var running = await ListProcessesAsync(trustedNow, cancellationToken).ConfigureAwait(false);

        // Each browser is judged on its own, so removing the extension from Chrome
        // locks Chrome and leaves Edge alone.
        var presence = new Dictionary<string, ExtensionPresence>(StringComparer.Ordinal);
        var policyPresence = new Dictionary<string, ExtensionPresence>(StringComparer.Ordinal);

        foreach (var browser in ManagedBrowser.All)
        {
            // Unknown counts as running, which only ever starts the grace clock early.
            var browserRunning = running is null
                || running.Any(p => IsProcessOf(browser, p) && SafeClassify(p) == BrowserClass.Managed);
            var current = _liveness.Evaluate(browser, browserRunning, SafeProbe(browser));

            if (current == ExtensionPresence.Missing
                && _lastPresence.GetValueOrDefault(browser.Name) != ExtensionPresence.Missing)
            {
                await RecordAsync(
                        EnforcementInsightKinds.ExtensionHeartbeatLost,
                        trustedNow,
                        cancellationToken,
                        ("browser", browser.Name))
                    .ConfigureAwait(false);
            }
            _lastPresence[browser.Name] = current;
            presence[browser.Name] = current;

            // The reported presence is always the truth; only what the policy does about
            // it is softened, so the log still says the extension is missing.
            policyPresence[browser.Name] = behaviour.LockBrowserWithoutExtension || current != ExtensionPresence.Missing
                ? current
                : ExtensionPresence.Starting;
        }

        var browsersRepaired = await ReconcileBrowserPolicyAsync(
            rules, plan, policyPresence, trustedNow, behaviour, cancellationToken).ConfigureAwait(false);

        var (blocked, unmanaged) = running is null
            ? (0, 0)
            : await ReconcileProcessesAsync(plan, running, trustedNow, behaviour, cancellationToken)
                .ConfigureAwait(false);

        return new ReconcileOutcome
        {
            BrowsersRepaired = browsersRepaired,
            ProcessesTerminated = blocked,
            UnmanagedBrowsersTerminated = unmanaged,
            Plan = plan,
            ExtensionPresence = presence[ManagedBrowser.Edge.Name],
            PresenceByBrowser = presence
        };
    }

    private async Task<int> ReconcileBrowserPolicyAsync(
        RuleSet rules,
        EnforcementPlan plan,
        IReadOnlyDictionary<string, ExtensionPresence> presence,
        DateTimeOffset? trustedNow,
        EnforcementBehaviour behaviour,
        CancellationToken cancellationToken)
    {
        // The permanent tier goes first in URLBlocklist, so the cap never cuts it.
        var permanentHosts = rules
            .Where(r => r.Kind == RuleKind.Website && r.Tier == RuleTier.Permanent)
            .Select(r => r.Pattern)
            .ToArray();

        var pinSafeSearch = plan.SafeSearchWebsites.Length > 0;

        var repaired = 0;

        foreach (var browser in ManagedBrowser.All)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var current = _registry.Read(browser);

                // The force-install list is shared, so what is there now goes into what
                // is wanted, and other software's entries survive the rewrite.
                var forcelist = current.TryGetValue(BrowserPolicy.ExtensionInstallForcelistValue, out var list) && list.IsList
                    ? list.Items
                    : null;

                var desired = BrowserPolicy.AllValues(
                    browser,
                    new BrowserPolicyInput(
                        presence[browser.Name], permanentHosts, plan.BlockedWebsites, pinSafeSearch, forcelist));

                if (PolicyMatches(current, desired)) continue;

                repaired++;

                // A dry run stops here: the difference is counted and reported, and
                // the registry is left exactly as it was.
                if (!behaviour.WritePolicy) continue;

                _registry.Write(browser, desired);

                await RecordAsync(
                    EnforcementInsightKinds.BrowserPolicyKeyAltered,
                    trustedNow,
                    cancellationToken,
                    ("browser", browser.Name)).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A locked or protected key is itself worth recording, and must not
                // stop the other browser or the process pass from running.
                await RecordAsync(
                    EnforcementInsightKinds.BrowserPolicyKeyAltered,
                    trustedNow,
                    cancellationToken,
                    ("browser", browser.Name),
                    ("error", ex.GetType().Name)).ConfigureAwait(false);
            }
        }

        return repaired;
    }

    private async Task<IReadOnlyList<RunningProcess>?> ListProcessesAsync(
        DateTimeOffset? trustedNow,
        CancellationToken cancellationToken)
    {
        try
        {
            return _processes.List();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Cannot enumerate this cycle. The policy pass still runs; the next cycle
            // tries again.
            await RecordAsync(
                EnforcementInsightKinds.BlockedApplicationTerminated,
                trustedNow,
                cancellationToken,
                ("error", ex.GetType().Name)).ConfigureAwait(false);
            return null;
        }
    }

    private InstallProbeResult SafeProbe(ManagedBrowser browser)
    {
        try
        {
            return _probe.Probe(browser);
        }
        catch
        {
            // Unreadable settings never lock the browser on their own; check-ins decide.
            return InstallProbeResult.Unknown;
        }
    }

    private async Task<(int Blocked, int Unmanaged)> ReconcileProcessesAsync(
        EnforcementPlan plan,
        IReadOnlyList<RunningProcess> running,
        DateTimeOffset? trustedNow,
        EnforcementBehaviour behaviour,
        CancellationToken cancellationToken)
    {
        var blockedNames = plan.BlockedProcesses
            .Select(NormaliseProcessName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var blocked = 0;
        var unmanaged = 0;

        foreach (var process in running)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var isBlockedApp = blockedNames.Contains(NormaliseProcessName(process.Name));
            var browserClass = isBlockedApp ? BrowserClass.NotABrowser : SafeClassify(process);

            if (!isBlockedApp && browserClass != BrowserClass.Unmanaged) continue;

            // A dry run counts what it would close and closes nothing.
            if (!behaviour.TerminateProcesses)
            {
                if (isBlockedApp) blocked++; else unmanaged++;
                continue;
            }

            if (!SafeTerminate(process.Pid)) continue;

            if (isBlockedApp)
            {
                blocked++;
                await RecordAsync(
                    EnforcementInsightKinds.BlockedApplicationTerminated,
                    trustedNow,
                    cancellationToken,
                    ("name", process.Name)).ConfigureAwait(false);
            }
            else
            {
                unmanaged++;
                await RecordAsync(
                    EnforcementInsightKinds.UnmanagedBrowserTerminated,
                    trustedNow,
                    cancellationToken,
                    ("name", process.Name),
                    ("path", process.ExecutablePath ?? "unknown")).ConfigureAwait(false);
            }
        }

        return (blocked, unmanaged);
    }

    /// <summary>Whether a process is this browser's own executable, by name.</summary>
    /// <remarks>The classifier then decides whether it is the genuine, installed one.</remarks>
    private static bool IsProcessOf(ManagedBrowser browser, RunningProcess process) =>
        string.Equals(
            NormaliseProcessName(process.Name),
            NormaliseProcessName(browser.ExecutableName),
            StringComparison.OrdinalIgnoreCase);

    private BrowserClass SafeClassify(RunningProcess process)
    {
        try
        {
            return _classifier.Classify(process);
        }
        catch
        {
            // A process that cannot be classified, gone or access-denied, is left
            // alone rather than killed on a guess. Never terminate on uncertainty.
            return BrowserClass.NotABrowser;
        }
    }

    private bool SafeTerminate(int pid)
    {
        try
        {
            return _processes.Terminate(pid);
        }
        catch
        {
            return false;
        }
    }

    private static bool PolicyMatches(
        IReadOnlyDictionary<string, PolicyValue> current,
        IReadOnlyDictionary<string, PolicyValue> desired)
    {
        foreach (var (name, want) in desired)
        {
            if (current.TryGetValue(name, out var have))
            {
                if (have != want) return false;
            }
            // An empty list is stored as no key at all, so its absence is a match. Without
            // this, an empty list would be rewritten, and logged as tampering, every cycle.
            else if (!(want.IsList && want.Items.Count == 0))
            {
                return false;
            }
        }

        return true;
    }

    private static string NormaliseProcessName(string name)
    {
        var trimmed = name.Trim();
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? trimmed[..^4] : trimmed;
    }

    private async Task RecordAsync(
        string kind,
        DateTimeOffset? trustedNow,
        CancellationToken cancellationToken,
        params (string Key, string Value)[] tags)
    {
        if (trustedNow is not { } now) return;

        await _insight.RecordAsync(
            new InsightEvent(
                Guid.NewGuid(),
                now,
                EnforcementInsightKinds.Category,
                kind,
                tags.ToDictionary(t => t.Key, t => t.Value)),
            cancellationToken).ConfigureAwait(false);
    }
}
