using FocusTool.Api.Enforcement;
using FocusTool.Core.Rules;

namespace FocusTool.Api.Enforcement.Tests;

/// <summary>
/// Each check builds a fresh service over the same file where it matters, so the
/// tests also prove a block survives a service restart.
/// </summary>
public sealed class FocusServiceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "focus-tests-" + Guid.NewGuid());
    private readonly ManualScheduleClock _clock = new();

    private string FilePath => Path.Combine(_directory, "focus.json");

    private FocusService Service() => new(FilePath, _clock);

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    private static bool Blocks(RuleSet rules, RuleKind kind, string pattern) =>
        rules.StrictestTier(new TargetKey(kind, pattern)) == RuleTier.Blocked;

    [Fact]
    public void AWorkSessionBlocksTheListUntilItsPlannedEnd()
    {
        var focus = Service();
        Assert.Null(focus.SetList(["youtube.com", "steam.exe"]));

        focus.StartBlock(25);

        var during = Service().Apply(RuleSet.Empty, _clock.Utc.AddMinutes(24));
        Assert.True(Blocks(during, RuleKind.Website, "youtube.com"));
        Assert.True(Blocks(during, RuleKind.Application, "steam.exe"));

        Assert.Empty(Service().Apply(RuleSet.Empty, _clock.Utc.AddMinutes(25)));
    }

    [Fact]
    public void AnEmptyListStartsNoBlock()
    {
        var focus = Service();

        focus.StartBlock(25);

        Assert.Null(focus.ActiveUntilUtc(_clock.Utc));
        Assert.False(focus.Changed.IsCompleted);
    }

    [Fact]
    public void TakingSomethingOffTheListDoesNotLiftTheRunningBlock()
    {
        var focus = Service();
        focus.SetList(["youtube.com", "reddit.com"]);
        focus.StartBlock(25);

        focus.SetList(["reddit.com"]);

        Assert.True(Blocks(focus.Apply(RuleSet.Empty, _clock.Utc), RuleKind.Website, "youtube.com"));
    }

    [Fact]
    public void AShorterSessionNeverCutsARunningBlockShort()
    {
        var focus = Service();
        focus.SetList(["youtube.com"]);
        focus.StartBlock(50);

        focus.StartBlock(5);

        Assert.Equal(_clock.Utc.AddMinutes(50), focus.ActiveUntilUtc(_clock.Utc));
    }

    [Fact]
    public void StartingABlockWakesTheLoop()
    {
        var focus = Service();
        focus.SetList(["youtube.com"]);
        var changed = focus.Changed;

        focus.StartBlock(25);

        Assert.True(changed.IsCompleted);
    }

    [Theory]
    [InlineData("you tube.com")]
    [InlineData("")]
    public void AnEntryThatIsNotASiteOrAppIsRefusedOrDropped(string pattern)
    {
        var focus = Service();

        var problem = focus.SetList([pattern]);

        Assert.True(problem is not null || focus.Current.Patterns.IsEmpty);
    }
}
