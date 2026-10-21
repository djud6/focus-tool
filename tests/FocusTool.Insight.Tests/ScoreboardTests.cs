using System.Reflection;
using FocusTool.Contracts.Insight;
using FocusTool.Insight;

namespace FocusTool.Insight.Tests;

internal sealed class FakeReader : IInsightReader
{
    private readonly List<InsightEvent> _events = [];

    public FakeReader Add(DateTimeOffset at, string category, string kind)
    {
        _events.Add(new InsightEvent(Guid.NewGuid(), at, category, kind, new Dictionary<string, string>()));
        return this;
    }

    public FakeReader Blocked(DateTimeOffset at, string pattern)
    {
        _events.Add(new InsightEvent(
            Guid.NewGuid(), at, WatchedKinds.EnforcementCategory, WatchedKinds.BlockTriggered,
            new Dictionary<string, string> { ["pattern"] = pattern }));
        return this;
    }

    public async IAsyncEnumerable<InsightEvent> QueryAsync(
        InsightQuery query,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var e in _events.Where(e => e.TrustedUtc >= query.FromUtc && e.TrustedUtc <= query.ToUtc))
        {
            if (query.Category is not null && e.Category != query.Category) continue;
            if (query.Kind is not null && e.Kind != query.Kind) continue;

            yield return e;
        }

        await Task.CompletedTask;
    }
}

public class ScoreboardTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    private static readonly DateOnly Monday = new(2026, 9, 14);

    private static DateTimeOffset At(DateOnly day, int hour) =>
        new(day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.Zero);

    [Fact]
    public async Task DaysWithNothingInThemStillAppear()
    {
        var board = new Scoreboard(new FakeReader());

        var days = await board.DailyAsync(Monday, Monday.AddDays(6), Utc);

        Assert.Equal(7, days.Count);
        Assert.All(days, d => Assert.Equal(0, d.TasksPlanned));
    }

    [Fact]
    public async Task BlockCountsSplitTodayThisWeekAndTheFourBefore()
    {
        var wednesday = Monday.AddDays(2);
        var reader = new FakeReader()
            .Blocked(At(wednesday, 9), "youtube.com")
            .Blocked(At(wednesday, 10), "youtube.com")
            .Blocked(At(Monday, 9), "youtube.com")
            .Blocked(At(Monday.AddDays(-3), 9), "youtube.com")
            .Blocked(At(Monday.AddDays(-20), 9), "youtube.com")
            .Blocked(At(Monday.AddDays(-35), 9), "youtube.com") // Five weeks back: outside.
            .Blocked(At(wednesday, 11), "reddit.com");          // Another pattern.

        var counts = await new Scoreboard(reader).BlockCountsAsync("youtube.com", wednesday, Utc);

        Assert.Equal(2, counts.Today);
        Assert.Equal(3, counts.ThisWeek);
        Assert.Equal(0.5, counts.FourWeekMean);
    }

    [Fact]
    public async Task EventsAreCountedIntoTheirOwnDay()
    {
        var reader = new FakeReader()
            .Add(At(Monday, 9), WatchedKinds.TasksCategory, WatchedKinds.TaskPlanned)
            .Add(At(Monday, 10), WatchedKinds.TasksCategory, WatchedKinds.TaskPlanned)
            .Add(At(Monday, 17), WatchedKinds.TasksCategory, WatchedKinds.TaskCompleted)
            .Add(At(Monday.AddDays(1), 9), WatchedKinds.TasksCategory, WatchedKinds.TaskPlanned);

        var days = await new Scoreboard(reader).DailyAsync(Monday, Monday.AddDays(1), Utc);

        Assert.Equal(2, days[0].TasksPlanned);
        Assert.Equal(1, days[0].TasksCompleted);
        Assert.Equal(1, days[1].TasksPlanned);
        Assert.Equal(0, days[1].TasksCompleted);
    }

    [Fact]
    public async Task TamperEventsAreCountedSeparatelyFromOrdinaryOnes()
    {
        var reader = new FakeReader()
            .Add(At(Monday, 9), WatchedKinds.EnforcementCategory, WatchedKinds.BlockTriggered)
            .Add(At(Monday, 10), WatchedKinds.EnforcementCategory, "UnmanagedBrowserTerminated")
            .Add(At(Monday, 11), WatchedKinds.EnforcementCategory, "SystemClockSet");

        var day = (await new Scoreboard(reader).DailyAsync(Monday, Monday, Utc)).Single();

        Assert.Equal(1, day.BlocksTriggered);
        Assert.Equal(2, day.TamperEvents);
    }

    [Fact]
    public async Task UnknownEventKindsAreIgnoredRatherThanMiscounted()
    {
        var reader = new FakeReader()
            .Add(At(Monday, 9), "something", "EntirelyNewKind");

        var day = (await new Scoreboard(reader).DailyAsync(Monday, Monday, Utc)).Single();

        Assert.Equal(0, day.TamperEvents);
        Assert.Equal(0, day.TasksPlanned);
    }

    [Fact]
    public async Task CompletionRateIsReportedPerWeek()
    {
        var reader = new FakeReader();

        // Four planned, three completed, all inside one week.
        for (var i = 0; i < 4; i++) reader.Add(At(Monday, 9 + i), WatchedKinds.TasksCategory, WatchedKinds.TaskPlanned);
        for (var i = 0; i < 3; i++) reader.Add(At(Monday, 13 + i), WatchedKinds.TasksCategory, WatchedKinds.TaskCompleted);

        var trends = await new Scoreboard(reader).TrendsAsync(Monday, Monday.AddDays(6), Utc);

        var point = Assert.Single(trends.CompletionRate.Points);

        Assert.Equal(Monday, point.PeriodStart);
        Assert.Equal(0.75, point.Value, 3);
        Assert.Equal(4, point.SampleSize);
    }

    /// <summary>
    /// Reporting zero for a week where nothing was planned would read as total
    /// failure, when the truth is that nothing was asked of it.
    /// </summary>
    [Fact]
    public async Task AWeekWithNothingPlannedHasNoCompletionRateAtAll()
    {
        var reader = new FakeReader()
            .Add(At(Monday, 9), WatchedKinds.EnforcementCategory, WatchedKinds.BlockTriggered);

        var trends = await new Scoreboard(reader).TrendsAsync(Monday, Monday.AddDays(6), Utc);

        Assert.Empty(trends.CompletionRate.Points);

        // Reliance is still reported, because zero planned tasks does not make the
        // blocker figure meaningless.
        Assert.Single(trends.BlockerReliance.Points);
    }

    [Fact]
    public async Task RelianceSumsBlocksRequestsAndTampering()
    {
        var reader = new FakeReader()
            .Add(At(Monday, 9), WatchedKinds.EnforcementCategory, WatchedKinds.BlockTriggered)
            .Add(At(Monday, 10), WatchedKinds.EnforcementCategory, WatchedKinds.BlockTriggered)
            .Add(At(Monday, 11), WatchedKinds.EnforcementCategory, WatchedKinds.UnlockRequested)
            .Add(At(Monday, 12), WatchedKinds.EnforcementCategory, "HostsFileAltered");

        var trends = await new Scoreboard(reader).TrendsAsync(Monday, Monday.AddDays(6), Utc);

        Assert.Equal(4, Assert.Single(trends.BlockerReliance.Points).Value);
    }

    [Fact]
    public async Task WeeksAreSplitOnMondays()
    {
        var reader = new FakeReader()
            .Add(At(Monday.AddDays(6), 9), WatchedKinds.TasksCategory, WatchedKinds.TaskPlanned)  // Sunday
            .Add(At(Monday.AddDays(7), 9), WatchedKinds.TasksCategory, WatchedKinds.TaskPlanned); // next Monday

        var trends = await new Scoreboard(reader).TrendsAsync(Monday, Monday.AddDays(13), Utc);

        Assert.Equal(2, trends.BlockerReliance.Points.Count);
        Assert.Equal(Monday, trends.BlockerReliance.Points[0].PeriodStart);
        Assert.Equal(Monday.AddDays(7), trends.BlockerReliance.Points[1].PeriodStart);
    }

    [Fact]
    public async Task AnInvertedRangeIsHandledRatherThanReturningNothing()
    {
        var days = await new Scoreboard(new FakeReader()).DailyAsync(Monday.AddDays(3), Monday, Utc);

        Assert.Equal(4, days.Count);
    }
}

/// <summary>
/// Guards the event names this module duplicates.
/// </summary>
/// <remarks>
/// The scoreboard cannot reference either side's constants, because the two sides
/// share no types by design, so it restates the names it counts. This test is the
/// price of that choice: it reads what each side actually publishes and asserts
/// the copies still match.
///
/// Without it, renaming an event on one side would leave a counter silently
/// reading zero, and a scoreboard quietly reporting zero looks exactly like a week
/// where nothing happened. That is the one failure that would not announce itself.
///
/// This project may reference both sides precisely because catching that is its
/// job. No production assembly may.
/// </remarks>
public class WatchedKindsDoNotDriftTests
{
    // Takes a Type rather than a generic parameter: the classes being inspected are
    // static, and a static type cannot be a type argument.
    private static IReadOnlySet<string> ConstantsOf(Type type) =>
        type
            .GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .Where(f => f is { IsLiteral: true, IsInitOnly: false } && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void ThePersonalNamesMatch()
    {
        Assert.Equal(FocusTool.Personal.PersonalInsightKinds.TasksCategory, WatchedKinds.TasksCategory);
        Assert.Equal(FocusTool.Personal.PersonalInsightKinds.PomodoroCategory, WatchedKinds.PomodoroCategory);
        Assert.Equal(FocusTool.Personal.PersonalInsightKinds.TaskPlanned, WatchedKinds.TaskPlanned);
        Assert.Equal(FocusTool.Personal.PersonalInsightKinds.TaskCompleted, WatchedKinds.TaskCompleted);
        Assert.Equal(FocusTool.Personal.PersonalInsightKinds.SessionCompleted, WatchedKinds.SessionCompleted);
    }

    [Fact]
    public void TheEnforcementNamesMatch()
    {
        Assert.Equal(FocusTool.Enforcement.EnforcementInsightKinds.Category, WatchedKinds.EnforcementCategory);
        Assert.Equal(FocusTool.Enforcement.EnforcementInsightKinds.BlockTriggered, WatchedKinds.BlockTriggered);
        Assert.Equal(FocusTool.Enforcement.EnforcementInsightKinds.UnlockRequested, WatchedKinds.UnlockRequested);
        Assert.Equal(
            FocusTool.Enforcement.EnforcementInsightKinds.UnlockRequestAbandoned,
            WatchedKinds.UnlockRequestAbandoned);
    }

    [Fact]
    public void EveryWatchedTamperNameStillExistsOnTheEnforcementSide()
    {
        var published = ConstantsOf(typeof(FocusTool.Enforcement.EnforcementInsightKinds));

        var missing = WatchedKinds.TamperKinds.Where(kind => !published.Contains(kind)).ToArray();

        Assert.True(
            missing.Length == 0,
            "The scoreboard counts tamper events that the enforcement side no longer publishes, so those counters "
            + $"will silently read zero: {string.Join(", ", missing)}.");
    }
}
