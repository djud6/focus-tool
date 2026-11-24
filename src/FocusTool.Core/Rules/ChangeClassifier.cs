using System.Collections.Immutable;

namespace FocusTool.Core.Rules;

/// <summary>Which path a proposed change to the rules has to take.</summary>
public enum ChangeOutcome
{
    /// <summary>The proposal permits exactly what the current rules permit.</summary>
    Unchanged = 0,

    /// <summary>The proposal permits strictly less. Applies immediately and for free.</summary>
    Tightening = 1,

    /// <summary>The proposal permits something the current rules do not. Requires the seven-day wait.</summary>
    Loosening = 2,

    /// <summary>The proposal touches the permanent tier. There is no path at all, wait included.</summary>
    Forbidden = 3
}

public enum ChangeReasonKind
{
    PermanentRuleRemoved,
    PermanentRuleAltered,
    PermanentTierAssigned,

    TimeOpened,
    BudgetIncreased,
    BudgetRemoved,
    SafeSearchDisabled,
    TameYouTubeDisabled,
    YouTubeChannelAdded,

    TimeClosed,
    BudgetIntroduced,
    BudgetDecreased,
    SafeSearchEnabled,
    TameYouTubeEnabled,
    YouTubeChannelRemoved
}

/// <summary>
/// One specific thing about a proposed change that pushes it into an outcome.
/// Reasons are kept rather than collapsed into a bare verdict, so the UI can say
/// why a change needs a wait and the Insight Log can record what was asked for.
/// </summary>
public sealed record ChangeReason(ChangeReasonKind Kind, TargetKey Target, string Description)
{
    public ChangeOutcome Severity => Kind switch
    {
        ChangeReasonKind.PermanentRuleRemoved
            or ChangeReasonKind.PermanentRuleAltered
            or ChangeReasonKind.PermanentTierAssigned => ChangeOutcome.Forbidden,

        ChangeReasonKind.TimeOpened
            or ChangeReasonKind.BudgetIncreased
            or ChangeReasonKind.BudgetRemoved
            or ChangeReasonKind.SafeSearchDisabled
            or ChangeReasonKind.TameYouTubeDisabled
            or ChangeReasonKind.YouTubeChannelAdded => ChangeOutcome.Loosening,

        _ => ChangeOutcome.Tightening
    };

    public override string ToString() => Description;
}

public sealed record ChangeClassification(ChangeOutcome Outcome, ImmutableArray<ChangeReason> Reasons)
{
    /// <summary>True when the change may be applied on the spot with no wait.</summary>
    public bool AppliesImmediately => Outcome is ChangeOutcome.Unchanged or ChangeOutcome.Tightening;

    public bool RequiresWait => Outcome is ChangeOutcome.Loosening;

    public bool IsForbidden => Outcome is ChangeOutcome.Forbidden;

    public IEnumerable<ChangeReason> ReasonsFor(ChangeOutcome outcome) =>
        Reasons.Where(r => r.Severity == outcome);
}

/// <summary>
/// Decides whether a proposed rule set tightens or loosens the current one.
/// </summary>
/// <remarks>
/// This is the rule the whole design rests on. Tightening is instant and free,
/// loosening costs seven days. Without it the system defeats itself, because at
/// three in the afternoon you would simply edit the evening window to start at three.
///
/// The decision is made by comparing the set of minutes each target permits,
/// which collapses adding a rule, removing a rule, changing a tier and editing a
/// schedule into one question. A proposal is a tightening exactly when, for every
/// target, it permits nothing that the current rules did not already permit.
/// </remarks>
public static class ChangeClassifier
{
    public static ChangeClassification Classify(RuleSet current, RuleSet proposed)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(proposed);

        var reasons = ImmutableArray.CreateBuilder<ChangeReason>();

        var targets = current.Targets
            .Concat(proposed.Targets)
            .Distinct()
            .OrderBy(t => t.ToString(), StringComparer.Ordinal);

        foreach (var target in targets)
        {
            AddPermanentTierReasons(current, proposed, target, reasons);
            AddTimeReasons(current, proposed, target, reasons);
            AddBudgetReasons(current, proposed, target, reasons);
            AddSafeSearchReasons(current, proposed, target, reasons);
            AddTameReasons(current, proposed, target, reasons);
            AddChannelReasons(current, proposed, target, reasons);
        }

        var outcome = ChangeOutcome.Unchanged;
        if (reasons.Any(r => r.Severity == ChangeOutcome.Forbidden))
        {
            outcome = ChangeOutcome.Forbidden;
        }
        else if (reasons.Any(r => r.Severity == ChangeOutcome.Loosening))
        {
            outcome = ChangeOutcome.Loosening;
        }
        else if (reasons.Count > 0)
        {
            outcome = ChangeOutcome.Tightening;
        }

        return new ChangeClassification(outcome, reasons.ToImmutable());
    }

    private static void AddPermanentTierReasons(
        RuleSet current,
        RuleSet proposed,
        TargetKey target,
        ImmutableArray<ChangeReason>.Builder reasons)
    {
        var wasPermanent = current.ForTarget(target).Any(r => r.Tier == RuleTier.Permanent);
        var isPermanent = proposed.ForTarget(target).Any(r => r.Tier == RuleTier.Permanent);

        if (wasPermanent && !isPermanent)
        {
            var targetSurvives = !proposed.ForTarget(target).IsEmpty;
            reasons.Add(new ChangeReason(
                targetSurvives ? ChangeReasonKind.PermanentRuleAltered : ChangeReasonKind.PermanentRuleRemoved,
                target,
                targetSurvives
                    ? $"{target} is permanent, so its tier cannot be lowered."
                    : $"{target} is permanent, so it cannot be removed."));
        }
        else if (!wasPermanent && isPermanent)
        {
            reasons.Add(new ChangeReason(
                ChangeReasonKind.PermanentTierAssigned,
                target,
                $"{target} cannot be made permanent. The permanent tier is seeded by the system and is " +
                "deliberately not assignable, so that nothing can be made irreversible in the moment."));
        }
    }

    private static void AddTimeReasons(
        RuleSet current,
        RuleSet proposed,
        TargetKey target,
        ImmutableArray<ChangeReason>.Builder reasons)
    {
        var before = current.PermittedMask(target);
        var after = proposed.PermittedMask(target);

        var opened = after.MinutesNotIn(before);
        if (opened > 0)
        {
            reasons.Add(new ChangeReason(
                ChangeReasonKind.TimeOpened,
                target,
                $"{target} would be permitted for {opened} minutes each week that it is not permitted now."));
        }

        var closed = before.MinutesNotIn(after);
        if (closed > 0)
        {
            reasons.Add(new ChangeReason(
                ChangeReasonKind.TimeClosed,
                target,
                $"{target} would lose {closed} permitted minutes each week."));
        }
    }

    private static void AddSafeSearchReasons(
        RuleSet current,
        RuleSet proposed,
        TargetKey target,
        ImmutableArray<ChangeReason>.Builder reasons)
    {
        var before = current.SafeSearchEnabled(target);
        var after = proposed.SafeSearchEnabled(target);

        if (before == after) return;

        reasons.Add(after
            ? new ChangeReason(
                ChangeReasonKind.SafeSearchEnabled,
                target,
                $"{target} would have safe search pinned while its window is open.")
            : new ChangeReason(
                ChangeReasonKind.SafeSearchDisabled,
                target,
                $"{target} would no longer have safe search pinned during its window."));
    }

    private static void AddTameReasons(
        RuleSet current,
        RuleSet proposed,
        TargetKey target,
        ImmutableArray<ChangeReason>.Builder reasons)
    {
        var before = current.TameYouTubeEnabled(target);
        var after = proposed.TameYouTubeEnabled(target);

        if (before == after) return;

        reasons.Add(after
            ? new ChangeReason(
                ChangeReasonKind.TameYouTubeEnabled,
                target,
                $"{target} would hide recommendations, end screens and Shorts, and stop autoplay, in its window.")
            : new ChangeReason(
                ChangeReasonKind.TameYouTubeDisabled,
                target,
                $"{target} would show recommendations, end screens and Shorts again, with autoplay, in its window."));
    }

    /// <remarks>
    /// A channel only opens YouTube while the target is otherwise blocked, so it counts
    /// only over minutes blocked both before and after. Elsewhere the time reasons
    /// already say everything: a new rule that blocks YouTube but keeps one channel
    /// is a tightening, and removing that rule is a loosening because of the time it
    /// opens, not the channel.
    /// </remarks>
    private static void AddChannelReasons(
        RuleSet current,
        RuleSet proposed,
        TargetKey target,
        ImmutableArray<ChangeReason>.Builder reasons)
    {
        var before = current.YouTubeChannels(target);
        var after = proposed.YouTubeChannels(target);

        if (before.IsEmpty && after.IsEmpty) return;

        var blockedInBoth = !current.PermittedMask(target).Union(proposed.PermittedMask(target)).IsFull;
        if (!blockedInBoth) return;

        foreach (var channel in after.Except(before, StringComparer.Ordinal))
        {
            reasons.Add(new ChangeReason(
                ChangeReasonKind.YouTubeChannelAdded,
                target,
                $"{target} would keep {channel} open while YouTube is blocked."));
        }

        foreach (var channel in before.Except(after, StringComparer.Ordinal))
        {
            reasons.Add(new ChangeReason(
                ChangeReasonKind.YouTubeChannelRemoved,
                target,
                $"{target} would block {channel} along with the rest of YouTube."));
        }
    }

    private static void AddBudgetReasons(
        RuleSet current,
        RuleSet proposed,
        TargetKey target,
        ImmutableArray<ChangeReason>.Builder reasons)
    {
        var before = current.BudgetMinutes(target);
        var after = proposed.BudgetMinutes(target);

        switch (before, after)
        {
            case (null, not null):
                reasons.Add(new ChangeReason(
                    ChangeReasonKind.BudgetIntroduced,
                    target,
                    $"{target} would gain a daily budget of {after} minutes."));
                break;

            case (not null, null):
                reasons.Add(new ChangeReason(
                    ChangeReasonKind.BudgetRemoved,
                    target,
                    $"{target} would lose its daily budget of {before} minutes."));
                break;

            case (not null, not null) when after > before:
                reasons.Add(new ChangeReason(
                    ChangeReasonKind.BudgetIncreased,
                    target,
                    $"{target} would have its daily budget raised from {before} to {after} minutes."));
                break;

            case (not null, not null) when after < before:
                reasons.Add(new ChangeReason(
                    ChangeReasonKind.BudgetDecreased,
                    target,
                    $"{target} would have its daily budget cut from {before} to {after} minutes."));
                break;
        }
    }
}
