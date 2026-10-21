using FocusTool.Core.Breaks;
using FocusTool.Core.Rules;

namespace FocusTool.Core.Tests;

public class BreakSettingsTests
{
    [Fact]
    public void TheDefaultsAreTheAgreedTable()
    {
        var settings = BreakSettings.Default;

        Assert.Equal(30, settings.LengthMinutes);
        Assert.Equal([0, 10, 30, 40, 60, 120, 120, 120, null], settings.WaitMinutes.ToArray());
        Assert.Null(settings.Problem());
    }

    [Fact]
    public void TheLastWaitCoversEveryCountBeyondTheTable()
    {
        var settings = new BreakSettings(30, [0, 10]);

        Assert.Equal(10, settings.WaitFor(1));
        Assert.Equal(10, settings.WaitFor(50));
    }

    [Theory]
    [InlineData(25, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void ALongerBreakIsALoosening(int length, bool stricter)
    {
        var proposed = new BreakSettings(length, BreakSettings.Default.WaitMinutes);

        Assert.Equal(stricter, proposed.IsNoLooserThan(BreakSettings.Default));
    }

    [Fact]
    public void AShorterWaitAnywhereIsALoosening()
    {
        var proposed = new BreakSettings(30, [0, 10, 30, 40, 60, 120, 120, 119, null]);

        Assert.False(proposed.IsNoLooserThan(BreakSettings.Default));
    }

    [Fact]
    public void ReplacingTheNextMorningWithMinutesIsALoosening()
    {
        var proposed = new BreakSettings(30, [0, 10, 30, 40, 60, 120, 120, 120, 1440]);

        Assert.False(proposed.IsNoLooserThan(BreakSettings.Default));
    }

    [Fact]
    public void AShorterTableIsComparedThroughItsLastEntry()
    {
        // Every count waits until the morning: stricter than any table.
        Assert.True(new BreakSettings(30, [null]).IsNoLooserThan(BreakSettings.Default));

        // Every count waits ten minutes: looser from the third break on.
        Assert.False(new BreakSettings(30, [10]).IsNoLooserThan(BreakSettings.Default));
    }

    [Fact]
    public void OutOfRangeSettingsAreRefused()
    {
        Assert.NotNull(new BreakSettings(4, [0]).Problem());
        Assert.NotNull(new BreakSettings(241, [0]).Problem());
        Assert.NotNull(new BreakSettings(30, []).Problem());
        Assert.NotNull(new BreakSettings(30, [-1]).Problem());
    }

    [Theory]
    [InlineData(13, 0, 1)]
    [InlineData(23, 0, 1)]
    [InlineData(0, 30, 1)]
    [InlineData(5, 50, 1)]
    [InlineData(6, 0, 1)]
    public void TheNextMorningIsSixOnTomorrowsDate(int hour, int minute, int days)
    {
        var now = new DateTime(2026, 10, 20, hour, minute, 0);

        Assert.Equal(new DateTime(2026, 10, 20, 6, 0, 0).AddDays(days), NextMorning.After(now));
    }

    [Fact]
    public void ABreakLiftsEverythingButThePermanentTier()
    {
        var rules = new RuleSet([
            new Rule("a", RuleKind.Website, "youtube.com", RuleTier.Blocked),
            new Rule("b", RuleKind.Website, "reddit.com", RuleTier.Scheduled,
                [new TimeWindow(DayOfWeek.Monday, new TimeOnly(18, 0), new TimeOnly(22, 0))]),
            new Rule("c", RuleKind.Website, "adult.example", RuleTier.Permanent)
        ]);

        var lifted = BreakEffect.Lift(rules);

        Assert.Equal(["c"], lifted.Rules.Select(r => r.Id));
    }
}
