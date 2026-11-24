using FocusTool.Core.Rules;

namespace FocusTool.Core.Tests;

/// <summary>
/// Channels kept open while YouTube is blocked follow the one rule: adding one waits
/// until morning, removing one is instant.
/// </summary>
public class YouTubeChannelTests
{
    private static readonly TimeWindow Evening = new(DayOfWeek.Wednesday, new TimeOnly(19, 0), new TimeOnly(22, 0));

    private static Rule YouTube(params string[] channels) =>
        new("yt", RuleKind.Website, "youtube.com", RuleTier.Scheduled, [Evening], youTubeChannels: channels);

    [Theory]
    [InlineData("3Blue1Brown", "@3blue1brown")]
    [InlineData("@3blue1brown", "@3blue1brown")]
    [InlineData("https://www.youtube.com/@3Blue1Brown/videos", "@3blue1brown")]
    [InlineData("youtube.com/@3blue1brown?si=abc", "@3blue1brown")]
    [InlineData("https://www.youtube.com/channel/UCYO_jab_esuFRV4b17AJtAw", "UCYO_jab_esuFRV4b17AJtAw")]
    [InlineData("UCYO_jab_esuFRV4b17AJtAw", "UCYO_jab_esuFRV4b17AJtAw")]
    public void AChannelIsTheSameHoweverItIsTyped(string typed, string expected)
    {
        Assert.Equal(expected, YouTubeChannel.Normalize(typed));
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://www.youtube.com/")]
    [InlineData("https://www.youtube.com/channel/not-an-id")]
    [InlineData("a b c")]
    public void NonsenseIsNotAChannel(string typed)
    {
        Assert.Null(YouTubeChannel.Normalize(typed));
    }

    [Fact]
    public void ARuleStoresItsChannelsNormalisedSortedAndOnce()
    {
        var rule = YouTube("@Veritasium", "3Blue1Brown", "@3blue1brown");

        Assert.Equal(["@3blue1brown", "@veritasium"], rule.YouTubeChannels.ToArray());
    }

    [Fact]
    public void ARuleRefusesSomethingThatIsNotAChannel()
    {
        Assert.Throws<ArgumentException>(() => YouTube("a b c"));
    }

    [Fact]
    public void ChannelsNeedAYouTubeRule()
    {
        Assert.Throws<ArgumentException>(() =>
            new Rule("r", RuleKind.Website, "reddit.com", RuleTier.Blocked, youTubeChannels: ["@3blue1brown"]));

        // A blocked rule is fine: YouTube blocked at all times, except these.
        var blocked = new Rule("yt", RuleKind.Website, "www.youtube.com", RuleTier.Blocked, youTubeChannels: ["@3blue1brown"]);
        Assert.Single(blocked.YouTubeChannels);
    }

    [Fact]
    public void AddingAChannelIsALoosening()
    {
        var result = ChangeClassifier.Classify(new RuleSet([YouTube()]), new RuleSet([YouTube("@3blue1brown")]));

        Assert.Equal(ChangeOutcome.Loosening, result.Outcome);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.YouTubeChannelAdded);
    }

    [Fact]
    public void RemovingAChannelIsATightening()
    {
        var result = ChangeClassifier.Classify(
            new RuleSet([YouTube("@3blue1brown", "@veritasium")]),
            new RuleSet([YouTube("@3blue1brown")]));

        Assert.Equal(ChangeOutcome.Tightening, result.Outcome);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.YouTubeChannelRemoved);
    }

    [Fact]
    public void BlockingYouTubeExceptOneChannelIsATightening()
    {
        // Nothing restricted YouTube before, so the channel opens nothing new.
        var result = ChangeClassifier.Classify(RuleSet.Empty, new RuleSet([YouTube("@3blue1brown")]));

        Assert.Equal(ChangeOutcome.Tightening, result.Outcome);
        Assert.DoesNotContain(result.Reasons, r => r.Kind == ChangeReasonKind.YouTubeChannelAdded);
    }

    [Fact]
    public void ASecondRuleCanOnlyNarrowTheChannels()
    {
        var rules = new RuleSet([
            YouTube("@3blue1brown", "@veritasium"),
            new Rule("yt2", RuleKind.Website, "youtube.com", RuleTier.Blocked, youTubeChannels: ["@3blue1brown"])]);

        Assert.Equal(["@3blue1brown"], rules.YouTubeChannels(new TargetKey(RuleKind.Website, "youtube.com")).ToArray());
    }

    [Fact]
    public void ARuleWithoutChannelsKeepsTheFingerprintItAlwaysHad()
    {
        var plain = new RuleSet([YouTube()]);

        Assert.NotEqual(RuleSetFingerprint.Compute(plain), RuleSetFingerprint.Compute(new RuleSet([YouTube("@3blue1brown")])));
        Assert.Equal(
            RuleSetFingerprint.Compute(plain),
            RuleSetFingerprint.Compute(new RuleSet([
                new Rule("yt", RuleKind.Website, "youtube.com", RuleTier.Scheduled, [Evening])])));
    }
}
