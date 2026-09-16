using System.Collections.Immutable;
using FocusTool.Core.Rules;

namespace FocusTool.Enforcement;

/// <summary>What enforcement should look like at one instant.</summary>
/// <remarks>
/// A pure snapshot, computed from the rules and the current local time and nothing
/// else. Separating the decision from the Windows operations that carry it out is
/// what lets the hard part, deciding what should be blocked right now, be tested on
/// any machine, while only the thin registry and process adapters need the VM.
///
/// "Blocked right now" folds the tiers and schedules together. A blocked or
/// permanent target is always here. A scheduled target is here only outside its
/// window. The enforcers never see a tier or a schedule, only this list, so a
/// window boundary is just the plan changing between one cycle and the next.
/// </remarks>
public sealed record EnforcementPlan
{
    /// <summary>Website patterns to block in the browser right now.</summary>
    public required ImmutableArray<string> BlockedWebsites { get; init; }

    /// <summary>Process names to terminate on sight right now.</summary>
    public required ImmutableArray<string> BlockedProcesses { get; init; }

    /// <summary>Website patterns whose safe search should be pinned right now.</summary>
    public required ImmutableArray<string> SafeSearchWebsites { get; init; }

    /// <summary>
    /// Website patterns that are permitted at the moment but restricted at other
    /// times. The browser still needs their rules loaded so a window closing takes
    /// effect without waiting for a policy refresh; the extension keys them off the
    /// clock. Kept distinct from <see cref="BlockedWebsites"/> so the distinction
    /// is explicit rather than inferred.
    /// </summary>
    public required ImmutableArray<string> ScheduledWebsites { get; init; }

    public static EnforcementPlan Empty { get; } = new()
    {
        BlockedWebsites = [],
        BlockedProcesses = [],
        SafeSearchWebsites = [],
        ScheduledWebsites = []
    };

    /// <summary>
    /// Computes the plan for a target set at a given local time.
    /// </summary>
    /// <param name="localNow">
    /// The effective local time, in the timezone the service currently honours,
    /// which lags a system timezone change by a day. Passed in rather than read so
    /// the delayed-adoption policy lives in one place and this stays pure.
    /// </param>
    public static EnforcementPlan For(RuleSet rules, DateTime localNow)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var blockedSites = ImmutableArray.CreateBuilder<string>();
        var blockedProcesses = ImmutableArray.CreateBuilder<string>();
        var safeSearch = ImmutableArray.CreateBuilder<string>();
        var scheduledSites = ImmutableArray.CreateBuilder<string>();

        foreach (var target in rules.Targets)
        {
            var mask = rules.PermittedMask(target);
            var permittedNow = mask.IsPermitted(localNow);

            switch (target.Kind)
            {
                case RuleKind.Website when !permittedNow:
                    blockedSites.Add(target.Pattern);
                    break;

                case RuleKind.Website when !mask.IsFull:
                    // Permitted now, but not always. The browser keeps its rule so
                    // the window can close without a policy round-trip.
                    scheduledSites.Add(target.Pattern);
                    break;

                case RuleKind.Application when !permittedNow:
                    blockedProcesses.Add(target.Pattern);
                    break;
            }

            // Safe search follows its window. Pin it only while the target is
            // reachable; there is nothing to filter once the target is blocked.
            if (target.Kind == RuleKind.Website && permittedNow && rules.SafeSearchEnabled(target))
            {
                safeSearch.Add(target.Pattern);
            }
        }

        return new EnforcementPlan
        {
            BlockedWebsites = Sorted(blockedSites),
            BlockedProcesses = Sorted(blockedProcesses),
            SafeSearchWebsites = Sorted(safeSearch),
            ScheduledWebsites = Sorted(scheduledSites)
        };
    }

    /// <summary>
    /// The most restrictive plan: everything ever restricted is blocked now.
    /// </summary>
    /// <remarks>
    /// Used when trusted time is unavailable. A schedule is wall-clock, so without a
    /// clock that can be trusted there is no honest way to say a window is open, and
    /// guessing open is the wrong direction to be wrong in. So every scheduled target
    /// is treated as closed and blocked alongside the always-blocked ones. Blocked and
    /// permanent tiers never needed a clock, so they are unaffected. Restrictions
    /// stay on through a time outage; they only ever get stricter, never looser.
    /// </remarks>
    public static EnforcementPlan FailClosed(RuleSet rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var blockedSites = ImmutableArray.CreateBuilder<string>();
        var blockedProcesses = ImmutableArray.CreateBuilder<string>();

        foreach (var target in rules.Targets)
        {
            // A fully permitted target has no rule that restricts it. Anything else
            // is restricted at some time, so during an outage it is blocked.
            if (rules.PermittedMask(target).IsFull) continue;

            switch (target.Kind)
            {
                case RuleKind.Website:
                    blockedSites.Add(target.Pattern);
                    break;
                case RuleKind.Application:
                    blockedProcesses.Add(target.Pattern);
                    break;
            }
        }

        return new EnforcementPlan
        {
            BlockedWebsites = Sorted(blockedSites),
            BlockedProcesses = Sorted(blockedProcesses),
            SafeSearchWebsites = [],
            ScheduledWebsites = []
        };
    }

    /// <summary>The next instant at or after <paramref name="localNow"/> when the plan changes.</summary>
    /// <remarks>
    /// Lets the reconciliation loop wake exactly at a window boundary instead of
    /// only catching it on the next poll, so a window opens and closes on time
    /// rather than up to a cycle late. Null when no rule has a schedule, since then
    /// nothing changes on its own.
    /// </remarks>
    public static DateTime? NextChange(RuleSet rules, DateTime localNow)
    {
        ArgumentNullException.ThrowIfNull(rules);

        DateTime? soonest = null;

        foreach (var target in rules.Targets)
        {
            var mask = rules.PermittedMask(target);
            if (mask.IsFull || mask.IsEmpty) continue; // Nothing scheduled to change.

            var permittedNow = mask.IsPermitted(localNow);

            // Walk minute by minute to the next flip. A week is 10,080 minutes, so
            // this is bounded and cheap, and it runs only when schedules exist.
            for (var minutes = 1; minutes <= WeeklyMask.MinutesPerWeek; minutes++)
            {
                var at = localNow.AddMinutes(minutes);
                if (mask.IsPermitted(at) != permittedNow)
                {
                    var boundary = Truncate(at);
                    if (soonest is null || boundary < soonest) soonest = boundary;
                    break;
                }
            }
        }

        return soonest;
    }

    private static ImmutableArray<string> Sorted(ImmutableArray<string>.Builder builder)
    {
        builder.Sort(StringComparer.Ordinal);
        return builder.ToImmutable();
    }

    private static DateTime Truncate(DateTime value) =>
        new(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0, value.Kind);
}
