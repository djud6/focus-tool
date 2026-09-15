using FocusTool.Core.Rules;

namespace FocusTool.Core.Tests;

/// <summary>
/// The tightening asymmetry is the load-bearing rule of the whole design, so it
/// gets the most tests. Tightening must be instant, loosening must cost seven
/// days, and the permanent tier must have no path at all.
/// </summary>
public class ChangeClassifierTests
{
    private static TimeWindow Window(DayOfWeek day, int startHour, int endHour) =>
        new(day, new TimeOnly(startHour, 0), new TimeOnly(endHour, 0));

    private static Rule Scheduled(string pattern, params TimeWindow[] windows) =>
        new($"s-{pattern}", RuleKind.Website, pattern, RuleTier.Scheduled, windows);

    private static Rule ScheduledWithBudget(string pattern, int budgetMinutes, params TimeWindow[] windows) =>
        new($"s-{pattern}", RuleKind.Website, pattern, RuleTier.Scheduled, windows, budgetMinutes);

    private static Rule ScheduledWithSafeSearch(string pattern, bool safeSearch, params TimeWindow[] windows) =>
        new($"s-{pattern}", RuleKind.Website, pattern, RuleTier.Scheduled, windows, null, safeSearch);

    private static Rule Blocked(string pattern) =>
        new($"b-{pattern}", RuleKind.Website, pattern, RuleTier.Blocked);

    private static Rule Permanent(string pattern) =>
        new($"p-{pattern}", RuleKind.Website, pattern, RuleTier.Permanent);

    private static RuleSet Set(params Rule[] rules) => new(rules);

    [Fact]
    public void IdenticalRuleSets_AreUnchanged()
    {
        var rules = Set(Blocked("youtube.com"));

        var result = ChangeClassifier.Classify(rules, Set(Blocked("youtube.com")));

        Assert.Equal(ChangeOutcome.Unchanged, result.Outcome);
        Assert.True(result.AppliesImmediately);
        Assert.Empty(result.Reasons);
    }

    [Fact]
    public void AddingABlock_IsTightening()
    {
        var result = ChangeClassifier.Classify(RuleSet.Empty, Set(Blocked("youtube.com")));

        Assert.Equal(ChangeOutcome.Tightening, result.Outcome);
        Assert.True(result.AppliesImmediately);
        Assert.False(result.RequiresWait);
    }

    [Fact]
    public void RemovingABlock_IsLoosening()
    {
        var result = ChangeClassifier.Classify(Set(Blocked("youtube.com")), RuleSet.Empty);

        Assert.Equal(ChangeOutcome.Loosening, result.Outcome);
        Assert.True(result.RequiresWait);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.TimeOpened);
    }

    [Fact]
    public void RaisingTierFromScheduledToBlocked_IsTightening()
    {
        var current = Set(Scheduled("reddit.com", Window(DayOfWeek.Wednesday, 18, 22)));
        var proposed = Set(Blocked("reddit.com"));

        Assert.Equal(ChangeOutcome.Tightening, ChangeClassifier.Classify(current, proposed).Outcome);
    }

    [Fact]
    public void LoweringTierFromBlockedToScheduled_IsLoosening()
    {
        var current = Set(Blocked("reddit.com"));
        var proposed = Set(Scheduled("reddit.com", Window(DayOfWeek.Wednesday, 18, 22)));

        Assert.Equal(ChangeOutcome.Loosening, ChangeClassifier.Classify(current, proposed).Outcome);
    }

    [Fact]
    public void ShrinkingAWindow_IsTightening()
    {
        var current = Set(Scheduled("reddit.com", Window(DayOfWeek.Wednesday, 18, 22)));
        var proposed = Set(Scheduled("reddit.com", Window(DayOfWeek.Wednesday, 19, 22)));

        var result = ChangeClassifier.Classify(current, proposed);

        Assert.Equal(ChangeOutcome.Tightening, result.Outcome);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.TimeClosed);
    }

    [Fact]
    public void WideningAWindow_IsLoosening()
    {
        var current = Set(Scheduled("reddit.com", Window(DayOfWeek.Wednesday, 18, 22)));
        var proposed = Set(Scheduled("reddit.com", Window(DayOfWeek.Wednesday, 17, 22)));

        Assert.Equal(ChangeOutcome.Loosening, ChangeClassifier.Classify(current, proposed).Outcome);
    }

    /// <summary>
    /// The case that motivates comparing sets of minutes rather than start and end
    /// times. Eighteen-to-twenty-two becoming nineteen-to-twenty-three is the same
    /// number of hours, so any duration-based check would wave it through, but it
    /// opens an hour that was previously closed.
    /// </summary>
    [Fact]
    public void ShiftingAWindowLater_IsLoosening_EvenThoughDurationIsUnchanged()
    {
        var current = Set(Scheduled("reddit.com", Window(DayOfWeek.Wednesday, 18, 22)));
        var proposed = Set(Scheduled("reddit.com", Window(DayOfWeek.Wednesday, 19, 23)));

        var result = ChangeClassifier.Classify(current, proposed);

        Assert.Equal(ChangeOutcome.Loosening, result.Outcome);

        var opened = Assert.Single(result.Reasons, r => r.Kind == ChangeReasonKind.TimeOpened);
        Assert.Contains("60 minutes", opened.Description);
    }

    [Fact]
    public void ReplacingARuleWithAStricterOne_IsTightening_BecauseIdentityIsTheTargetNotTheRuleId()
    {
        var current = Set(Scheduled("reddit.com", Window(DayOfWeek.Wednesday, 18, 22)));

        // Different rule id, same target, stricter tier.
        var proposed = Set(new Rule("entirely-different-id", RuleKind.Website, "reddit.com", RuleTier.Blocked));

        Assert.Equal(ChangeOutcome.Tightening, ChangeClassifier.Classify(current, proposed).Outcome);
    }

    [Fact]
    public void ChangingOnlyThePatternCasing_IsUnchanged()
    {
        var current = Set(Blocked("YouTube.com"));
        var proposed = Set(Blocked("youtube.com"));

        Assert.Equal(ChangeOutcome.Unchanged, ChangeClassifier.Classify(current, proposed).Outcome);
    }

    [Fact]
    public void RemovingAPermanentRule_IsForbidden()
    {
        var result = ChangeClassifier.Classify(Set(Permanent("example-adult-site.com")), RuleSet.Empty);

        Assert.Equal(ChangeOutcome.Forbidden, result.Outcome);
        Assert.True(result.IsForbidden);
        Assert.False(result.RequiresWait);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.PermanentRuleRemoved);
    }

    [Fact]
    public void LoweringAPermanentTier_IsForbidden()
    {
        var current = Set(Permanent("example-adult-site.com"));
        var proposed = Set(Blocked("example-adult-site.com"));

        var result = ChangeClassifier.Classify(current, proposed);

        Assert.Equal(ChangeOutcome.Forbidden, result.Outcome);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.PermanentRuleAltered);
    }

    [Fact]
    public void MakingSomethingPermanent_IsForbidden_BecauseThatTierIsNotUserAssignable()
    {
        var current = Set(Blocked("chess.com"));
        var proposed = Set(Permanent("chess.com"));

        var result = ChangeClassifier.Classify(current, proposed);

        Assert.Equal(ChangeOutcome.Forbidden, result.Outcome);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.PermanentTierAssigned);
    }

    [Fact]
    public void ForbiddenOutranksLoosening_WhenAChangeDoesBoth()
    {
        var current = Set(Permanent("example-adult-site.com"), Blocked("youtube.com"));
        var proposed = RuleSet.Empty;

        var result = ChangeClassifier.Classify(current, proposed);

        Assert.Equal(ChangeOutcome.Forbidden, result.Outcome);
        Assert.NotEmpty(result.ReasonsFor(ChangeOutcome.Loosening));
    }

    [Fact]
    public void AddingASecondRuleToAPermanentTarget_IsAllowed_BecauseItCannotWiden()
    {
        var current = Set(Permanent("example-adult-site.com"));
        var proposed = Set(Permanent("example-adult-site.com"), Blocked("example-adult-site.com"));

        var result = ChangeClassifier.Classify(current, proposed);

        Assert.True(result.AppliesImmediately);
        Assert.False(result.IsForbidden);
    }

    // --- Safe search. Window-following, so turning it off widens what is reachable. ---

    [Fact]
    public void EnablingSafeSearch_IsTightening()
    {
        var window = Window(DayOfWeek.Monday, 9, 17);
        var current = Set(ScheduledWithSafeSearch("google.com", false, window));
        var proposed = Set(ScheduledWithSafeSearch("google.com", true, window));

        var result = ChangeClassifier.Classify(current, proposed);

        Assert.Equal(ChangeOutcome.Tightening, result.Outcome);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.SafeSearchEnabled);
    }

    [Fact]
    public void DisablingSafeSearch_IsLoosening()
    {
        var window = Window(DayOfWeek.Monday, 9, 17);
        var current = Set(ScheduledWithSafeSearch("google.com", true, window));
        var proposed = Set(ScheduledWithSafeSearch("google.com", false, window));

        var result = ChangeClassifier.Classify(current, proposed);

        Assert.Equal(ChangeOutcome.Loosening, result.Outcome);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.SafeSearchDisabled);
    }

    // --- Budgets. Deferred from version one, but the classifier already handles them. ---

    [Fact]
    public void IntroducingABudget_IsTightening()
    {
        var window = Window(DayOfWeek.Saturday, 18, 22);
        var current = Set(Scheduled("chess.com", window));
        var proposed = Set(ScheduledWithBudget("chess.com", 90, window));

        var result = ChangeClassifier.Classify(current, proposed);

        Assert.Equal(ChangeOutcome.Tightening, result.Outcome);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.BudgetIntroduced);
    }

    [Fact]
    public void RaisingABudget_IsLoosening()
    {
        var window = Window(DayOfWeek.Saturday, 18, 22);
        var current = Set(ScheduledWithBudget("chess.com", 60, window));
        var proposed = Set(ScheduledWithBudget("chess.com", 120, window));

        Assert.Equal(ChangeOutcome.Loosening, ChangeClassifier.Classify(current, proposed).Outcome);
    }

    [Fact]
    public void CuttingABudget_IsTightening()
    {
        var window = Window(DayOfWeek.Saturday, 18, 22);
        var current = Set(ScheduledWithBudget("chess.com", 120, window));
        var proposed = Set(ScheduledWithBudget("chess.com", 60, window));

        Assert.Equal(ChangeOutcome.Tightening, ChangeClassifier.Classify(current, proposed).Outcome);
    }

    [Fact]
    public void RemovingABudget_IsLoosening()
    {
        var window = Window(DayOfWeek.Saturday, 18, 22);
        var current = Set(ScheduledWithBudget("chess.com", 60, window));
        var proposed = Set(Scheduled("chess.com", window));

        var result = ChangeClassifier.Classify(current, proposed);

        Assert.Equal(ChangeOutcome.Loosening, result.Outcome);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.BudgetRemoved);
    }
}
