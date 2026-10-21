using FocusTool.Core.Rules;

namespace FocusTool.Core.Tests;

/// <summary>YouTube taming follows the one rule: on at once, off the next morning.</summary>
public class TameYouTubeTests
{
    private static readonly TimeWindow Evening = new(DayOfWeek.Wednesday, new TimeOnly(19, 0), new TimeOnly(22, 0));

    private static Rule YouTube(bool tame) =>
        new("yt", RuleKind.Website, "youtube.com", RuleTier.Scheduled, [Evening], tameYouTube: tame);

    [Fact]
    public void TurningItOnIsATightening()
    {
        var result = ChangeClassifier.Classify(new RuleSet([YouTube(false)]), new RuleSet([YouTube(true)]));

        Assert.Equal(ChangeOutcome.Tightening, result.Outcome);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.TameYouTubeEnabled);
    }

    [Fact]
    public void TurningItOffIsALoosening()
    {
        var result = ChangeClassifier.Classify(new RuleSet([YouTube(true)]), new RuleSet([YouTube(false)]));

        Assert.Equal(ChangeOutcome.Loosening, result.Outcome);
        Assert.True(result.RequiresWait);
        Assert.Contains(result.Reasons, r => r.Kind == ChangeReasonKind.TameYouTubeDisabled);
    }

    [Fact]
    public void ItNeedsAWindow()
    {
        Assert.Throws<ArgumentException>(() =>
            new Rule("yt", RuleKind.Website, "youtube.com", RuleTier.Blocked, tameYouTube: true));
    }

    [Fact]
    public void ARuleWithoutItKeepsTheFingerprintItAlwaysHad()
    {
        // Pending requests are matched by fingerprint, so a new field must not change
        // the fingerprint of rules that do not use it.
        var plain = new RuleSet([YouTube(false)]);
        var tamed = new RuleSet([YouTube(true)]);

        Assert.NotEqual(RuleSetFingerprint.Compute(plain), RuleSetFingerprint.Compute(tamed));
        Assert.Equal(
            RuleSetFingerprint.Compute(plain),
            RuleSetFingerprint.Compute(new RuleSet([
                new Rule("yt", RuleKind.Website, "youtube.com", RuleTier.Scheduled, [Evening])])));
    }
}
