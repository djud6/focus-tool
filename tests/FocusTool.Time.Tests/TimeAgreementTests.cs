using FocusTool.Time;

namespace FocusTool.Time.Tests;

public class TimeAgreementTests
{
    private static readonly DateTimeOffset Base = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    private static TimeSourceReading At(string name, double secondsOffset, bool authenticated = false) =>
        new(name, Base.AddSeconds(secondsOffset), authenticated);

    [Fact]
    public void TooFewResponses_IsNotAgreement()
    {
        var result = TimeAgreement.Evaluate([At("a", 0, authenticated: true), At("b", 0)]);

        Assert.False(result.Agreed);
        Assert.Equal(TimeAgreementFailure.TooFewResponses, result.Failure);
        Assert.Null(result.Utc);
    }

    [Fact]
    public void ThreeCloseSourcesWithOneAuthenticated_Agree()
    {
        var result = TimeAgreement.Evaluate([
            At("a", -0.4, authenticated: true),
            At("b", 0),
            At("c", 0.5)
        ]);

        Assert.True(result.Agreed);
        Assert.Equal(3, result.AgreeingSources);
        Assert.NotNull(result.Utc);
        Assert.True(result.Spread < TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void AnOutlierIsExcluded_WhenEnoughSourcesRemain()
    {
        var result = TimeAgreement.Evaluate([
            At("a", 0, authenticated: true),
            At("b", 0.2),
            At("c", 0.3),
            At("liar", 7200)
        ]);

        Assert.True(result.Agreed);
        Assert.Equal(3, result.AgreeingSources);
        Assert.Equal(4, result.RespondingSources);
    }

    [Fact]
    public void WidelyScatteredSources_DoNotAgree()
    {
        var result = TimeAgreement.Evaluate([
            At("a", -600, authenticated: true),
            At("b", 0),
            At("c", 600)
        ]);

        Assert.False(result.Agreed);
        Assert.Equal(TimeAgreementFailure.SourcesDisagreed, result.Failure);
    }

    /// <summary>
    /// The case the authentication requirement exists for. An administrator can
    /// point every plain time server at a local listener and manufacture unanimous
    /// agreement on any time at all. Unanimity among sources that cannot prove who
    /// they are is worth nothing.
    /// </summary>
    [Fact]
    public void UnanimousButUnauthenticatedSources_DoNotAgree()
    {
        var result = TimeAgreement.Evaluate([
            At("forged-a", 0),
            At("forged-b", 0),
            At("forged-c", 0),
            At("forged-d", 0)
        ]);

        Assert.False(result.Agreed);
        Assert.Equal(TimeAgreementFailure.NoAuthenticatedSourceAgreed, result.Failure);
    }

    [Fact]
    public void AnAuthenticatedSourceThatDisagrees_DoesNotSatisfyTheRequirement()
    {
        // The pinned source is the honest one here, and it is the outlier precisely
        // because the others are lying. Agreement must fail rather than discard it.
        var result = TimeAgreement.Evaluate([
            At("pinned", 7200, authenticated: true),
            At("forged-a", 0),
            At("forged-b", 0),
            At("forged-c", 0)
        ]);

        Assert.False(result.Agreed);
        Assert.Equal(TimeAgreementFailure.NoAuthenticatedSourceAgreed, result.Failure);
    }

    [Fact]
    public void AgreementCanBeMadeMoreLenientDeliberately()
    {
        var policy = new TimeAgreementPolicy
        {
            MinimumSources = 2,
            RequireAuthenticatedSource = false,
            Tolerance = TimeSpan.FromMinutes(5)
        };

        var result = TimeAgreement.Evaluate([At("a", 0), At("b", 60)], policy);

        Assert.True(result.Agreed);
        Assert.Equal(2, result.AgreeingSources);
    }

    [Fact]
    public void TheAgreedTimeIsAReadingSomeSourceActuallyReported()
    {
        var readings = new[] { At("a", -1, authenticated: true), At("b", 0), At("c", 1) };

        var result = TimeAgreement.Evaluate(readings);

        Assert.True(result.Agreed);
        Assert.Contains(result.Utc!.Value, readings.Select(r => r.Utc));
    }

    [Fact]
    public void SpreadReportsTheWidthOfTheAgreeingSet()
    {
        var result = TimeAgreement.Evaluate([
            At("a", -1, authenticated: true),
            At("b", 0),
            At("c", 1)
        ]);

        Assert.Equal(TimeSpan.FromSeconds(2), result.Spread);
    }
}
