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

    /// <summary>
    /// Website patterns reachable right now whose rule tames YouTube. Empty during a
    /// break, because a break lifts the rule and with it the taming.
    /// </summary>
    public ImmutableArray<string> TamedWebsites { get; init; } = [];

    /// <summary>
    /// YouTube patterns that would be blocked right now, but whose rule keeps some
    /// channels open. Kept out of <see cref="BlockedWebsites"/>, because a browser
    /// block cannot tell one channel from another; the extension enforces these on
    /// the page instead, letting only the named channels through.
    /// </summary>
    public ImmutableArray<ChannelLimit> ChannelLimitedWebsites { get; init; } = [];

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
        var tamedSites = ImmutableArray.CreateBuilder<string>();
        var channelLimited = ImmutableArray.CreateBuilder<ChannelLimit>();

        foreach (var target in rules.Targets)
        {
            var mask = rules.PermittedMask(target);
            var permittedNow = mask.IsPermitted(localNow);

            switch (target.Kind)
            {
                case RuleKind.Website when !permittedNow && rules.YouTubeChannels(target) is { IsEmpty: false } channels:
                    channelLimited.Add(new ChannelLimit(target.Pattern, channels));
                    break;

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

            // Taming, likewise, only while the window is open.
            if (target.Kind == RuleKind.Website && permittedNow && rules.TameYouTubeEnabled(target))
            {
                tamedSites.Add(target.Pattern);
            }
        }

        return new EnforcementPlan
        {
            BlockedWebsites = Sorted(blockedSites),
            BlockedProcesses = Sorted(blockedProcesses),
            SafeSearchWebsites = Sorted(safeSearch),
            ScheduledWebsites = Sorted(scheduledSites),
            TamedWebsites = Sorted(tamedSites),
            ChannelLimitedWebsites = [.. channelLimited.OrderBy(l => l.Pattern, StringComparer.Ordinal)]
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

    /// <summary>
    /// When a target next becomes reachable, for the block page to state. Null when it
    /// never does, which is what a blocked or permanent target is.
    /// </summary>
    /// <remarks>
    /// Returns <paramref name="localNow"/>, truncated to the minute, when the target is
    /// reachable already. The block page can be shown a moment after a window opens,
    /// and "opens now" is the honest answer then.
    /// </remarks>
    public static DateTime? NextOpening(RuleSet rules, TargetKey target, DateTime localNow)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var mask = rules.PermittedMask(target);
        if (mask.IsEmpty) return null;
        if (mask.IsPermitted(localNow)) return Truncate(localNow);

        for (var minutes = 1; minutes <= WeeklyMask.MinutesPerWeek; minutes++)
        {
            var at = localNow.AddMinutes(minutes);
            if (mask.IsPermitted(at)) return Truncate(at);
        }

        return null;
    }

    private static ImmutableArray<string> Sorted(ImmutableArray<string>.Builder builder)
    {
        builder.Sort(StringComparer.Ordinal);
        return builder.ToImmutable();
    }

    private static DateTime Truncate(DateTime value) =>
        new(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0, value.Kind);
}

/// <summary>A YouTube pattern blocked right now except for these channels.</summary>
public sealed record ChannelLimit(string Pattern, ImmutableArray<string> Channels);
