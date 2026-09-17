using FocusTool.Contracts.Insight;
using FocusTool.Core.Rules;
using FocusTool.Enforcement.Browser;
using FocusTool.Time;

namespace FocusTool.Enforcement;

/// <summary>What one reconciliation cycle did. Returned so it can be asserted in tests.</summary>
public sealed record ReconcileOutcome
{
    public required int BrowsersRepaired { get; init; }
    public required int ProcessesTerminated { get; init; }
    public required int UnmanagedBrowsersTerminated { get; init; }
    public required EnforcementPlan Plan { get; init; }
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
    private readonly string? _extensionId;

    /// <param name="extensionId">
    /// The extension's Edge Add-ons id, or null until it is published. A value that
    /// is not a well-formed id is refused here, at startup, rather than silently
    /// writing a policy that installs nothing.
    /// </param>
    public EnforcementReconciler(
        IPolicyRegistry registry,
        IProcessController processes,
        IBrowserClassifier classifier,
        IInsightSink insight,
        string? extensionId)
    {
        if (extensionId is not null && !BrowserPolicy.IsValidExtensionId(extensionId))
        {
            throw new ArgumentException(
                "The Edge extension id must be 32 characters from a to p, as shown on its Edge Add-ons page.",
                nameof(extensionId));
        }

        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));
        _classifier = classifier ?? throw new ArgumentNullException(nameof(classifier));
        _insight = insight ?? throw new ArgumentNullException(nameof(insight));
        _extensionId = extensionId;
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
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(schedule);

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

        var browsersRepaired = await ReconcileBrowserPolicyAsync(rules, plan, trustedNow, cancellationToken)
            .ConfigureAwait(false);

        var (blocked, unmanaged) = await ReconcileProcessesAsync(plan, trustedNow, cancellationToken)
            .ConfigureAwait(false);

        return new ReconcileOutcome
        {
            BrowsersRepaired = browsersRepaired,
            ProcessesTerminated = blocked,
            UnmanagedBrowsersTerminated = unmanaged,
            Plan = plan
        };
    }

    private async Task<int> ReconcileBrowserPolicyAsync(
        RuleSet rules,
        EnforcementPlan plan,
        DateTimeOffset? trustedNow,
        CancellationToken cancellationToken)
    {
        // The permanent tier is what browser-level host blocking backstops, so it is
        // the set that goes into URLBlocklist.
        var permanentHosts = rules
            .Where(r => r.Kind == RuleKind.Website && r.Tier == RuleTier.Permanent)
            .Select(r => r.Pattern)
            .ToArray();

        var pinSafeSearch = plan.SafeSearchWebsites.Length > 0;

        var repaired = 0;

        foreach (var browser in ManagedBrowser.All)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var desired = BrowserPolicy.AllValues(
                new BrowserPolicyInput(_extensionId, permanentHosts, plan.BlockedWebsites, pinSafeSearch));

            try
            {
                if (PolicyMatches(_registry.Read(browser), desired)) continue;

                _registry.Write(browser, desired);
                repaired++;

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

    private async Task<(int Blocked, int Unmanaged)> ReconcileProcessesAsync(
        EnforcementPlan plan,
        DateTimeOffset? trustedNow,
        CancellationToken cancellationToken)
    {
        var blockedNames = plan.BlockedProcesses
            .Select(NormaliseProcessName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var blocked = 0;
        var unmanaged = 0;

        IReadOnlyList<RunningProcess> running;
        try
        {
            running = _processes.List();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Cannot enumerate this cycle. The browser policy pass already ran, so
            // return rather than throw and let the next cycle try again.
            await RecordAsync(
                EnforcementInsightKinds.BlockedApplicationTerminated,
                trustedNow,
                cancellationToken,
                ("error", ex.GetType().Name)).ConfigureAwait(false);
            return (0, 0);
        }

        foreach (var process in running)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var isBlockedApp = blockedNames.Contains(NormaliseProcessName(process.Name));
            var browserClass = isBlockedApp ? BrowserClass.NotABrowser : SafeClassify(process);

            if (!isBlockedApp && browserClass != BrowserClass.Unmanaged) continue;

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
            if (!current.TryGetValue(name, out var have) || have != want) return false;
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
