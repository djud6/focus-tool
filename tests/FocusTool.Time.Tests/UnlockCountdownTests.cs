using FocusTool.Time;

namespace FocusTool.Time.Tests;

public class UnlockCountdownTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 15, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Runs a fresh countdown forward by the given duration in steps small enough
    /// that the single-credit cap never applies, which is how a running service
    /// actually behaves: it synchronises every fifteen minutes.
    /// </summary>
    private static UnlockCountdown CreditOver(TimeSpan duration, TimeSpan? step = null)
    {
        var stepSize = step ?? TimeSpan.FromHours(12);
        var countdown = UnlockCountdown.Start().Credit(Start).Countdown;

        var credited = TimeSpan.Zero;
        var now = Start;

        while (credited < duration)
        {
            var next = credited + stepSize > duration ? duration - credited : stepSize;
            now += next;
            credited += next;
            countdown = countdown.Credit(now).Countdown;
        }

        return countdown;
    }

    [Fact]
    public void ANewCountdownHasCreditedNothing()
    {
        var countdown = UnlockCountdown.Start();

        Assert.Equal(TimeSpan.Zero, countdown.Elapsed);
        Assert.Null(countdown.LastCreditedTrustedUtc);
        Assert.False(countdown.IsComplete);
        Assert.Equal(TimeSpan.FromDays(7), countdown.Remaining);
    }

    [Fact]
    public void TheFirstReadingEstablishesABaselineAndCreditsNothing()
    {
        var outcome = UnlockCountdown.Start().Credit(Start);

        Assert.Equal(TimeSpan.Zero, outcome.Credited);
        Assert.Equal(TimeSpan.Zero, outcome.Countdown.Elapsed);
        Assert.Equal(Start, outcome.Countdown.LastCreditedTrustedUtc);
    }

    [Fact]
    public void SubsequentReadingsCreditTheTimeBetweenThem()
    {
        var countdown = UnlockCountdown.Start().Credit(Start).Countdown;

        var outcome = countdown.Credit(Start.AddHours(6));

        Assert.Equal(TimeSpan.FromHours(6), outcome.Credited);
        Assert.Equal(TimeSpan.FromHours(6), outcome.Countdown.Elapsed);
        Assert.False(outcome.CapApplied);
    }

    [Fact]
    public void ManySmallCreditsAccumulateToCompletion()
    {
        var countdown = UnlockCountdown.Start().Credit(Start).Countdown;
        var now = Start;

        // A quarter of an hour at a time, which is the normal synchronisation
        // cadence, for slightly over seven days.
        for (var i = 0; i < 7 * 24 * 4; i++)
        {
            now = now.AddMinutes(15);
            countdown = countdown.Credit(now).Countdown;
        }

        Assert.True(countdown.IsComplete);
        Assert.Equal(TimeSpan.Zero, countdown.Remaining);
    }

    [Fact]
    public void CompletionHappensExactlyAtSevenDays()
    {
        var justShort = CreditOver(TimeSpan.FromDays(7) - TimeSpan.FromSeconds(1));
        Assert.False(justShort.IsComplete);

        var exact = justShort.Credit(justShort.LastCreditedTrustedUtc!.Value.AddSeconds(1)).Countdown;
        Assert.True(exact.IsComplete);
    }

    /// <summary>
    /// The common gap, and the one the cap must not punish. A laptop switched off
    /// over a weekend is ordinary life, not tampering.
    /// </summary>
    [Fact]
    public void AWeekendWithTheMachineOffIsCreditedInFull()
    {
        var countdown = UnlockCountdown.Start().Credit(Start).Countdown;

        var outcome = countdown.Credit(Start.AddDays(2));

        Assert.False(outcome.CapApplied);
        Assert.Equal(TimeSpan.FromDays(2), outcome.Credited);
    }

    /// <summary>
    /// The clock keeps a high-water mark, so trusted time should never move
    /// backwards. If it somehow does, the countdown must absorb it rather than
    /// rewind, because rewinding is the outcome an attacker wants.
    /// </summary>
    [Fact]
    public void TimeMovingBackwardsCreditsNothingAndLeavesTheBaselineAlone()
    {
        var countdown = UnlockCountdown.Start()
            .Credit(Start).Countdown
            .Credit(Start.AddHours(10)).Countdown;

        var outcome = countdown.Credit(Start.AddHours(2));

        Assert.True(outcome.WentBackwards);
        Assert.Equal(TimeSpan.Zero, outcome.Credited);
        Assert.Equal(TimeSpan.FromHours(10), outcome.Countdown.Elapsed);
        Assert.Equal(Start.AddHours(10), outcome.Countdown.LastCreditedTrustedUtc);
    }

    [Fact]
    public void ASingleEnormousJumpIsClipped()
    {
        var countdown = UnlockCountdown.Start().Credit(Start).Countdown;

        var outcome = countdown.Credit(Start.AddDays(30));

        Assert.True(outcome.CapApplied);
        Assert.Equal(UnlockCountdown.MaxSingleCredit, outcome.Credited);
        Assert.False(outcome.Countdown.IsComplete);
    }

    [Fact]
    public void ClippingStillAdvancesTheBaseline_SoTheLostTimeIsNotCreditedLater()
    {
        var countdown = UnlockCountdown.Start().Credit(Start).Countdown;

        var afterJump = countdown.Credit(Start.AddDays(30)).Countdown;
        var next = afterJump.Credit(Start.AddDays(30).AddHours(1));

        Assert.Equal(TimeSpan.FromHours(1), next.Credited);
        Assert.Equal(UnlockCountdown.MaxSingleCredit + TimeSpan.FromHours(1), next.Countdown.Elapsed);
    }

    [Fact]
    public void ResettingRestartsTheWaitFromZero()
    {
        var countdown = CreditOver(TimeSpan.FromDays(6));

        Assert.Equal(TimeSpan.FromDays(6), countdown.Elapsed);

        var reset = countdown.Reset();

        Assert.Equal(TimeSpan.Zero, reset.Elapsed);
        Assert.Null(reset.LastCreditedTrustedUtc);
        Assert.Equal(TimeSpan.FromDays(7), reset.Remaining);
    }

    [Fact]
    public void PausingCreditsNothing_ButDoesNotLoseProgress()
    {
        // Trusted time was unavailable for a while, so Credit was simply not
        // called. Progress made before the gap must survive it.
        var countdown = CreditOver(TimeSpan.FromDays(3));

        Assert.Equal(TimeSpan.FromDays(3), countdown.Elapsed);

        var afterGap = countdown.Credit(countdown.LastCreditedTrustedUtc!.Value.AddHours(4)).Countdown;

        Assert.Equal(TimeSpan.FromDays(3).Add(TimeSpan.FromHours(4)), afterGap.Elapsed);
    }
}
