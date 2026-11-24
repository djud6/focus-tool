using FocusTool.Core.Rules;
using FocusTool.Enforcement;

namespace FocusTool.Enforcement.Tests;

public class EnforcementPlanTests
{
    // A fixed Wednesday, so weekday windows are easy to reason about.
    private static readonly DateTime WedNoon = new(2026, 9, 16, 12, 0, 0, DateTimeKind.Unspecified);

    private static Rule Blocked(string pattern) => new("b", RuleKind.Website, pattern, RuleTier.Blocked);

    private static Rule BlockedApp(string pattern) => new("a", RuleKind.Application, pattern, RuleTier.Blocked);

    private static Rule Scheduled(string pattern, int startHour, int endHour, bool safeSearch = false) =>
        new("s", RuleKind.Website, pattern, RuleTier.Scheduled,
            [new TimeWindow(DayOfWeek.Wednesday, new TimeOnly(startHour, 0), new TimeOnly(endHour, 0))],
            safeSearch: safeSearch);

    [Fact]
    public void NoRulesBlockNothing()
    {
        var plan = EnforcementPlan.For(RuleSet.Empty, WedNoon);

        Assert.Empty(plan.BlockedWebsites.ToArray());
        Assert.Empty(plan.BlockedProcesses.ToArray());
        Assert.Empty(plan.SafeSearchWebsites.ToArray());
    }

    [Fact]
    public void ABlockedSiteIsAlwaysInThePlan()
    {
        var plan = EnforcementPlan.For(new RuleSet([Blocked("youtube.com")]), WedNoon);

        Assert.Equal(["youtube.com"], plan.BlockedWebsites.ToArray());
    }

    [Fact]
    public void APermanentSiteIsBlocked()
    {
        var rules = new RuleSet([new Rule("p", RuleKind.Website, "adult.example", RuleTier.Permanent)]);

        Assert.Equal(["adult.example"], EnforcementPlan.For(rules, WedNoon).BlockedWebsites.ToArray());
    }

    [Fact]
    public void BlockedApplicationsGoToTheProcessList()
    {
        var plan = EnforcementPlan.For(new RuleSet([BlockedApp("steam.exe")]), WedNoon);

        Assert.Equal(["steam.exe"], plan.BlockedProcesses.ToArray());
        Assert.Empty(plan.BlockedWebsites.ToArray());
    }

    [Fact]
    public void AScheduledSiteInsideItsWindowIsNotBlockedButIsStillTracked()
    {
        // Reddit 10:00-14:00, and it is noon.
        var plan = EnforcementPlan.For(new RuleSet([Scheduled("reddit.com", 10, 14)]), WedNoon);

        Assert.Empty(plan.BlockedWebsites.ToArray());
        Assert.Equal(["reddit.com"], plan.ScheduledWebsites.ToArray());
    }

    [Fact]
    public void AScheduledSiteOutsideItsWindowIsBlocked()
    {
        // Reddit 18:00-22:00, and it is noon.
        var plan = EnforcementPlan.For(new RuleSet([Scheduled("reddit.com", 18, 22)]), WedNoon);

        Assert.Equal(["reddit.com"], plan.BlockedWebsites.ToArray());
        Assert.Empty(plan.ScheduledWebsites.ToArray());
    }

    [Fact]
    public void SafeSearchIsPinnedOnlyWhileTheWindowIsOpen()
    {
        var open = EnforcementPlan.For(new RuleSet([Scheduled("google.com", 10, 14, safeSearch: true)]), WedNoon);
        Assert.Equal(["google.com"], open.SafeSearchWebsites.ToArray());

        var closed = EnforcementPlan.For(new RuleSet([Scheduled("google.com", 18, 22, safeSearch: true)]), WedNoon);
        Assert.Empty(closed.SafeSearchWebsites.ToArray());
    }

    [Fact]
    public void NextChangeFindsAWindowClosing()
    {
        // Open 10:00-14:00. From noon the next change is 14:00.
        var rules = new RuleSet([Scheduled("reddit.com", 10, 14)]);

        var next = EnforcementPlan.NextChange(rules, WedNoon);

        Assert.Equal(new DateTime(2026, 9, 16, 14, 0, 0, DateTimeKind.Unspecified), next);
    }

    [Fact]
    public void NextChangeFindsAWindowOpening()
    {
        // Opens 18:00. From noon the next change is 18:00.
        var rules = new RuleSet([Scheduled("reddit.com", 18, 22)]);

        var next = EnforcementPlan.NextChange(rules, WedNoon);

        Assert.Equal(new DateTime(2026, 9, 16, 18, 0, 0, DateTimeKind.Unspecified), next);
    }

    [Fact]
    public void NextChangeIsTheSoonestAcrossAllRules()
    {
        var rules = new RuleSet([
            new Rule("a", RuleKind.Website, "reddit.com", RuleTier.Scheduled,
                [new TimeWindow(DayOfWeek.Wednesday, new TimeOnly(10, 0), new TimeOnly(20, 0))]),
            new Rule("b", RuleKind.Website, "news.example", RuleTier.Scheduled,
                [new TimeWindow(DayOfWeek.Wednesday, new TimeOnly(10, 0), new TimeOnly(14, 0))])
        ]);

        // news closes at 14:00, before reddit at 20:00.
        Assert.Equal(new DateTime(2026, 9, 16, 14, 0, 0, DateTimeKind.Unspecified),
            EnforcementPlan.NextChange(rules, WedNoon));
    }

    [Fact]
    public void NextChangeIsNullWhenNothingIsScheduled()
    {
        var rules = new RuleSet([Blocked("youtube.com")]);

        Assert.Null(EnforcementPlan.NextChange(rules, WedNoon));
    }

    [Fact]
    public void YouTubeIsTamedOnlyWhileItsWindowIsOpen()
    {
        static RuleSet Tamed(int start, int end) => new([
            new Rule("yt", RuleKind.Website, "youtube.com", RuleTier.Scheduled,
                [new TimeWindow(DayOfWeek.Wednesday, new TimeOnly(start, 0), new TimeOnly(end, 0))],
                tameYouTube: true)]);

        Assert.Equal(["youtube.com"], EnforcementPlan.For(Tamed(10, 14), WedNoon).TamedWebsites.ToArray());
        Assert.Empty(EnforcementPlan.For(Tamed(18, 22), WedNoon).TamedWebsites);
    }

    [Fact]
    public void ChannelsKeepYouTubeOffTheBlockListOnlyWhileItIsBlocked()
    {
        static RuleSet Limited(int start, int end) => new([
            new Rule("yt", RuleKind.Website, "youtube.com", RuleTier.Scheduled,
                [new TimeWindow(DayOfWeek.Wednesday, new TimeOnly(start, 0), new TimeOnly(end, 0))],
                youTubeChannels: ["@3blue1brown"])]);

        // Outside the window: limited to the channel, and not blocked outright.
        var blocked = EnforcementPlan.For(Limited(18, 22), WedNoon);
        Assert.Empty(blocked.BlockedWebsites);
        var limit = Assert.Single(blocked.ChannelLimitedWebsites);
        Assert.Equal("youtube.com", limit.Pattern);
        Assert.Equal(["@3blue1brown"], limit.Channels.ToArray());

        // Inside it: YouTube is open, so there is nothing to limit.
        var open = EnforcementPlan.For(Limited(10, 14), WedNoon);
        Assert.Empty(open.ChannelLimitedWebsites);
        Assert.Equal(["youtube.com"], open.ScheduledWebsites.ToArray());
    }

    [Fact]
    public void NextOpeningIsTheStartOfTheNextWindow()
    {
        var rules = new RuleSet([Scheduled("reddit.com", 18, 22)]);

        Assert.Equal(new DateTime(2026, 9, 16, 18, 0, 0, DateTimeKind.Unspecified),
            EnforcementPlan.NextOpening(rules, new TargetKey(RuleKind.Website, "reddit.com"), WedNoon));
    }

    [Fact]
    public void NextOpeningIsNowInsideAWindow()
    {
        var rules = new RuleSet([Scheduled("reddit.com", 10, 14)]);

        Assert.Equal(WedNoon,
            EnforcementPlan.NextOpening(rules, new TargetKey(RuleKind.Website, "reddit.com"), WedNoon));
    }

    [Fact]
    public void NextOpeningIsNullForABlockedTarget()
    {
        var rules = new RuleSet([Blocked("youtube.com")]);

        Assert.Null(EnforcementPlan.NextOpening(rules, new TargetKey(RuleKind.Website, "youtube.com"), WedNoon));
    }
}
