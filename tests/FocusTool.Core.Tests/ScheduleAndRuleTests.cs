using FocusTool.Core.Rules;

namespace FocusTool.Core.Tests;

public class WeeklyMaskTests
{
    [Fact]
    public void FullMask_PermitsEveryMinuteOfTheWeek()
    {
        var mask = WeeklyMask.Full();

        Assert.True(mask.IsFull);
        Assert.False(mask.IsEmpty);
        Assert.Equal(WeeklyMask.MinutesPerWeek, mask.PermittedMinutes);
    }

    [Fact]
    public void EmptyMask_PermitsNothing()
    {
        var mask = WeeklyMask.Empty();

        Assert.True(mask.IsEmpty);
        Assert.Equal(0, mask.PermittedMinutes);
    }

    [Fact]
    public void AWindow_PermitsExactlyItsMinutes()
    {
        var mask = WeeklyMask.FromWindows([
            new TimeWindow(DayOfWeek.Wednesday, new TimeOnly(18, 0), new TimeOnly(22, 0))
        ]);

        Assert.Equal(240, mask.PermittedMinutes);
        Assert.True(mask.IsPermitted(DayOfWeek.Wednesday, new TimeOnly(18, 0)));
        Assert.True(mask.IsPermitted(DayOfWeek.Wednesday, new TimeOnly(21, 59)));
        Assert.False(mask.IsPermitted(DayOfWeek.Wednesday, new TimeOnly(22, 0)));
        Assert.False(mask.IsPermitted(DayOfWeek.Wednesday, new TimeOnly(17, 59)));
    }

    [Fact]
    public void OverlappingWindows_AreUnioned_NotDoubleCounted()
    {
        var mask = WeeklyMask.FromWindows([
            new TimeWindow(DayOfWeek.Monday, new TimeOnly(18, 0), new TimeOnly(22, 0)),
            new TimeWindow(DayOfWeek.Monday, new TimeOnly(20, 0), new TimeOnly(23, 0))
        ]);

        Assert.Equal(300, mask.PermittedMinutes);
    }

    [Fact]
    public void AWindowCrossingMidnight_SpillsIntoTheFollowingDay()
    {
        var mask = WeeklyMask.FromWindows([
            new TimeWindow(DayOfWeek.Monday, new TimeOnly(22, 0), new TimeOnly(2, 0))
        ]);

        Assert.Equal(240, mask.PermittedMinutes);
        Assert.True(mask.IsPermitted(DayOfWeek.Monday, new TimeOnly(23, 30)));
        Assert.True(mask.IsPermitted(DayOfWeek.Tuesday, new TimeOnly(1, 30)));
        Assert.False(mask.IsPermitted(DayOfWeek.Tuesday, new TimeOnly(2, 0)));
    }

    [Fact]
    public void AWindowCrossingTheEndOfTheWeek_WrapsToSunday()
    {
        var mask = WeeklyMask.FromWindows([
            new TimeWindow(DayOfWeek.Saturday, new TimeOnly(23, 0), new TimeOnly(1, 0))
        ]);

        Assert.Equal(120, mask.PermittedMinutes);
        Assert.True(mask.IsPermitted(DayOfWeek.Saturday, new TimeOnly(23, 30)));
        Assert.True(mask.IsPermitted(DayOfWeek.Sunday, new TimeOnly(0, 30)));
    }

    [Fact]
    public void SubsetContainment_IsDirectional()
    {
        var wide = WeeklyMask.FromWindows([
            new TimeWindow(DayOfWeek.Friday, new TimeOnly(18, 0), new TimeOnly(23, 0))
        ]);
        var narrow = WeeklyMask.FromWindows([
            new TimeWindow(DayOfWeek.Friday, new TimeOnly(19, 0), new TimeOnly(22, 0))
        ]);

        Assert.True(narrow.IsSubsetOf(wide));
        Assert.False(wide.IsSubsetOf(narrow));
        Assert.Equal(0, narrow.MinutesNotIn(wide));
        Assert.Equal(120, wide.MinutesNotIn(narrow));
    }

    [Fact]
    public void EverythingIsASubsetOfFull_AndEmptyIsASubsetOfEverything()
    {
        var some = WeeklyMask.FromWindows([
            new TimeWindow(DayOfWeek.Sunday, new TimeOnly(9, 0), new TimeOnly(10, 0))
        ]);

        Assert.True(some.IsSubsetOf(WeeklyMask.Full()));
        Assert.True(WeeklyMask.Empty().IsSubsetOf(some));
        Assert.False(WeeklyMask.Full().IsSubsetOf(some));
    }
}

public class TimeWindowTests
{
    [Fact]
    public void AWindowWithEqualStartAndEnd_IsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            new TimeWindow(DayOfWeek.Monday, new TimeOnly(18, 0), new TimeOnly(18, 0)));
    }

    [Theory]
    [InlineData(18, 22, false, 240)]
    [InlineData(22, 2, true, 240)]
    [InlineData(23, 1, true, 120)]
    public void DurationAccountsForMidnightWrap(int startHour, int endHour, bool wraps, int expectedMinutes)
    {
        var window = new TimeWindow(DayOfWeek.Monday, new TimeOnly(startHour, 0), new TimeOnly(endHour, 0));

        Assert.Equal(wraps, window.WrapsMidnight);
        Assert.Equal(expectedMinutes, (int)window.Duration.TotalMinutes);
    }
}

public class RuleTests
{
    private static TimeWindow AnyWindow() =>
        new(DayOfWeek.Monday, new TimeOnly(18, 0), new TimeOnly(22, 0));

    [Fact]
    public void AScheduledRuleWithoutWindows_IsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            new Rule("r1", RuleKind.Website, "reddit.com", RuleTier.Scheduled));
    }

    [Fact]
    public void ABlockedRuleWithWindows_IsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            new Rule("r1", RuleKind.Website, "reddit.com", RuleTier.Blocked, [AnyWindow()]));
    }

    [Fact]
    public void ABudgetWithoutASchedule_IsRejected()
    {
        // A budget with no window is available all morning until it runs out,
        // which is the interleaving failure budgets are supposed to prevent.
        var error = Assert.Throws<ArgumentException>(() =>
            new Rule("r1", RuleKind.Website, "chess.com", RuleTier.Blocked, budgetMinutes: 90));

        Assert.Contains("budget", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ANonPositiveBudget_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Rule("r1", RuleKind.Website, "chess.com", RuleTier.Scheduled, [AnyWindow()], budgetMinutes: 0));
    }

    [Fact]
    public void PatternsAreNormalised_SoTargetIdentityIsCaseInsensitive()
    {
        var upper = new Rule("r1", RuleKind.Website, "  YouTube.COM  ", RuleTier.Blocked);
        var lower = new Rule("r2", RuleKind.Website, "youtube.com", RuleTier.Blocked);

        Assert.Equal("youtube.com", upper.Pattern);
        Assert.Equal(lower.Target, upper.Target);
    }

    [Fact]
    public void SameSpellingUnderDifferentKinds_AreDifferentTargets()
    {
        var site = new Rule("r1", RuleKind.Website, "steam", RuleTier.Blocked);
        var app = new Rule("r2", RuleKind.Application, "steam", RuleTier.Blocked);

        Assert.NotEqual(site.Target, app.Target);
    }

    [Theory]
    [InlineData(RuleTier.Blocked)]
    [InlineData(RuleTier.Permanent)]
    public void SafeSearchOnARuleWithNoWindow_IsRejected(RuleTier tier)
    {
        // Safe search follows a window. A rule that permits nothing has none, so
        // the flag would be silently meaningless rather than wrong-but-visible.
        var error = Assert.Throws<ArgumentException>(() =>
            new Rule("r1", RuleKind.Website, "google.com", tier, safeSearch: true));

        Assert.Contains("window", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SafeSearchOnAnApplicationRule_IsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            new Rule("r1", RuleKind.Application, "steam.exe", RuleTier.Scheduled, [AnyWindow()], safeSearch: true));
    }

    [Theory]
    [InlineData(RuleTier.Blocked)]
    [InlineData(RuleTier.Permanent)]
    public void RulesThatPermitNothing_HaveAnEmptyMask(RuleTier tier)
    {
        var rule = new Rule("r1", RuleKind.Website, "example.com", tier);

        Assert.True(rule.PermittedMask().IsEmpty);
    }
}

public class RuleSetTests
{
    private static TimeWindow Window(DayOfWeek day, int startHour, int endHour) =>
        new(day, new TimeOnly(startHour, 0), new TimeOnly(endHour, 0));

    [Fact]
    public void AnUnrestrictedTarget_IsFullyPermitted()
    {
        var set = new RuleSet([new Rule("r1", RuleKind.Website, "reddit.com", RuleTier.Blocked)]);

        var mask = set.PermittedMask(new TargetKey(RuleKind.Website, "wikipedia.org"));

        Assert.True(mask.IsFull);
    }

    [Fact]
    public void TwoRulesOnOneTarget_Intersect_SoASecondRuleCanOnlyNarrow()
    {
        var set = new RuleSet([
            new Rule("r1", RuleKind.Website, "reddit.com", RuleTier.Scheduled, [Window(DayOfWeek.Monday, 18, 22)]),
            new Rule("r2", RuleKind.Website, "reddit.com", RuleTier.Scheduled, [Window(DayOfWeek.Monday, 20, 23)])
        ]);

        var mask = set.PermittedMask(new TargetKey(RuleKind.Website, "reddit.com"));

        Assert.Equal(120, mask.PermittedMinutes);
        Assert.True(mask.IsPermitted(DayOfWeek.Monday, new TimeOnly(21, 0)));
        Assert.False(mask.IsPermitted(DayOfWeek.Monday, new TimeOnly(19, 0)));
    }

    [Fact]
    public void DuplicateRuleIds_AreRejected()
    {
        Assert.Throws<ArgumentException>(() => new RuleSet([
            new Rule("same", RuleKind.Website, "a.com", RuleTier.Blocked),
            new Rule("same", RuleKind.Website, "b.com", RuleTier.Blocked)
        ]));
    }

    [Fact]
    public void StrictestTier_ReportsTheHighestTierOnATarget()
    {
        var set = new RuleSet([
            new Rule("r1", RuleKind.Website, "x.com", RuleTier.Scheduled, [Window(DayOfWeek.Monday, 18, 22)]),
            new Rule("r2", RuleKind.Website, "x.com", RuleTier.Permanent)
        ]);

        Assert.Equal(RuleTier.Permanent, set.StrictestTier(new TargetKey(RuleKind.Website, "x.com")));
        Assert.Null(set.StrictestTier(new TargetKey(RuleKind.Website, "unknown.com")));
    }

    [Fact]
    public void TheTightestBudgetWins_WhenSeveralApply()
    {
        var set = new RuleSet([
            new Rule("r1", RuleKind.Website, "chess.com", RuleTier.Scheduled, [Window(DayOfWeek.Monday, 18, 22)], 120),
            new Rule("r2", RuleKind.Website, "chess.com", RuleTier.Scheduled, [Window(DayOfWeek.Monday, 18, 22)], 45)
        ]);

        Assert.Equal(45, set.BudgetMinutes(new TargetKey(RuleKind.Website, "chess.com")));
    }
}
