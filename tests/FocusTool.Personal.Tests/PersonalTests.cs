using FocusTool.Contracts.Insight;
using FocusTool.Insight;
using FocusTool.Personal;
using FocusTool.Personal.Storage;
using Microsoft.Data.Sqlite;

namespace FocusTool.Personal.Tests;

public class DomainTests
{
    private static readonly DateOnly Today = new(2026, 9, 15);
    private static readonly DateTimeOffset Noon = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ATaskNeedsATitle(string title) =>
        Assert.Throws<ArgumentException>(() => new DailyTask(Guid.NewGuid(), Today, title));

    [Fact]
    public void ATaskTitleIsTrimmedAndBlankNotesBecomeNull()
    {
        var task = new DailyTask(Guid.NewGuid(), Today, "  write the plan  ", "   ");

        Assert.Equal("write the plan", task.Title);
        Assert.Null(task.Notes);
    }

    [Fact]
    public void OnlyACompletedTaskMayCarryACompletionTime() =>
        Assert.Throws<ArgumentException>(() =>
            new DailyTask(Guid.NewGuid(), Today, "x", status: DailyTaskStatus.Abandoned, completedAtUtc: Noon));

    [Fact]
    public void CompletingATaskStampsIt()
    {
        var completed = new DailyTask(Guid.NewGuid(), Today, "x")
            .WithStatus(DailyTaskStatus.Completed, Noon);

        Assert.Equal(DailyTaskStatus.Completed, completed.Status);
        Assert.Equal(Noon, completed.CompletedAtUtc);
        Assert.True(completed.IsResolved);
    }

    /// <summary>
    /// A task completed while time was untrusted is honestly undated rather than
    /// borrowing a number from a clock the user could have set.
    /// </summary>
    [Fact]
    public void CompletingWithoutTrustedTimeLeavesTheStampNull()
    {
        var completed = new DailyTask(Guid.NewGuid(), Today, "x")
            .WithStatus(DailyTaskStatus.Completed, null);

        Assert.Equal(DailyTaskStatus.Completed, completed.Status);
        Assert.Null(completed.CompletedAtUtc);
    }

    [Fact]
    public void MovingAwayFromCompletedClearsTheStamp()
    {
        var reopened = new DailyTask(Guid.NewGuid(), Today, "x")
            .WithStatus(DailyTaskStatus.Completed, Noon)
            .WithStatus(DailyTaskStatus.Planned, Noon);

        Assert.Null(reopened.CompletedAtUtc);
    }

    [Fact]
    public void ASessionNeedsAPositiveLength() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PomodoroSession(Guid.NewGuid(), Noon, 0, SessionPhase.Work));

    [Fact]
    public void ARunningSessionCannotHaveEnded() =>
        Assert.Throws<ArgumentException>(() =>
            new PomodoroSession(Guid.NewGuid(), Noon, 25, SessionPhase.Work, endedAtUtc: Noon.AddMinutes(25)));

    [Fact]
    public void ASessionCannotEndBeforeItStarted() =>
        Assert.Throws<ArgumentException>(() =>
            new PomodoroSession(Guid.NewGuid(), Noon, 25, SessionPhase.Work, SessionOutcome.Completed,
                endedAtUtc: Noon.AddMinutes(-5)));

    [Fact]
    public void FinishingASessionRequiresATerminalOutcome()
    {
        var session = new PomodoroSession(Guid.NewGuid(), Noon, 25, SessionPhase.Work);

        Assert.Throws<ArgumentException>(() => session.Finish(SessionOutcome.Running, Noon));
    }

    [Fact]
    public void AnEventCannotEndBeforeItStarts() =>
        Assert.Throws<ArgumentException>(() =>
            new CalendarEvent(Guid.NewGuid(), "standup", Noon, Noon.AddHours(-1)));
}

public abstract class PersonalDatabaseTest : IAsyncLifetime
{
    private string _directory = string.Empty;

    protected PersonalDatabase Database { get; private set; } = null!;

    protected InsightDatabase Insight { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _directory = Path.Combine(Path.GetTempPath(), "focus-tool-personal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        Database = new PersonalDatabase(Path.Combine(_directory, "personal.db"));
        await Database.InitialiseAsync();

        Insight = new InsightDatabase(Path.Combine(_directory, "insight.db"));
        await Insight.InitialiseAsync();
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
        return Task.CompletedTask;
    }
}

public class StorageTests : PersonalDatabaseTest
{
    private static readonly DateOnly Today = new(2026, 9, 15);
    private static readonly DateTimeOffset Noon = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ATaskRoundTrips()
    {
        var store = new SqliteTaskStore(Database);
        var task = new DailyTask(Guid.NewGuid(), Today, "write the plan", "before lunch", createdAtUtc: Noon);

        await store.SaveAsync(task);

        var loaded = Assert.Single(await store.ForDateAsync(Today));

        Assert.Equal(task.Id, loaded.Id);
        Assert.Equal("write the plan", loaded.Title);
        Assert.Equal("before lunch", loaded.Notes);
        Assert.Equal(DailyTaskStatus.Planned, loaded.Status);
        Assert.Equal(Noon, loaded.CreatedAtUtc);
    }

    [Fact]
    public async Task TasksAreFetchedByTheirOwnDayOnly()
    {
        var store = new SqliteTaskStore(Database);

        await store.SaveAsync(new DailyTask(Guid.NewGuid(), Today, "today"));
        await store.SaveAsync(new DailyTask(Guid.NewGuid(), Today.AddDays(1), "tomorrow"));

        Assert.Equal("today", (await store.ForDateAsync(Today)).Single().Title);
        Assert.Equal(2, (await store.ForRangeAsync(Today, Today.AddDays(1))).Count);
    }

    [Fact]
    public async Task UpdatingATaskDoesNotCreateASecondOne()
    {
        var store = new SqliteTaskStore(Database);
        var task = new DailyTask(Guid.NewGuid(), Today, "x");

        await store.SaveAsync(task);
        await store.SaveAsync(task.WithStatus(DailyTaskStatus.Completed, Noon));

        var loaded = Assert.Single(await store.ForDateAsync(Today));

        Assert.Equal(DailyTaskStatus.Completed, loaded.Status);
        Assert.Equal(Noon, loaded.CompletedAtUtc);
    }

    [Fact]
    public async Task ASessionRoundTripsAndCanBeFinished()
    {
        var store = new SqlitePomodoroStore(Database);
        var taskId = Guid.NewGuid();
        var session = new PomodoroSession(Guid.NewGuid(), Noon, 25, SessionPhase.Work, taskId: taskId);

        await store.SaveAsync(session);
        await store.SaveAsync(session.Finish(SessionOutcome.Completed, Noon.AddMinutes(25)));

        var loaded = await store.GetAsync(session.Id);

        Assert.NotNull(loaded);
        Assert.Equal(SessionOutcome.Completed, loaded!.Outcome);
        Assert.Equal(Noon.AddMinutes(25), loaded.EndedAtUtc);
        Assert.Equal(taskId, loaded.TaskId);
        Assert.Equal(25, loaded.PlannedMinutes);
    }

    /// <summary>
    /// A multi-day event should appear on every day it covers, not only the day it
    /// began on, so the range query matches on overlap rather than containment.
    /// </summary>
    [Fact]
    public async Task AMultiDayEventAppearsOnTheDaysItSpans()
    {
        var store = new SqliteCalendarStore(Database);

        await store.SaveAsync(new CalendarEvent(
            Guid.NewGuid(), "conference", Noon.AddDays(-2), Noon.AddDays(2)));

        var middleDay = await store.ForRangeAsync(Noon, Noon.AddHours(12));

        Assert.Single(middleDay);
    }

    [Fact]
    public async Task AnEventCanBeDeleted()
    {
        var store = new SqliteCalendarStore(Database);
        var calendarEvent = new CalendarEvent(Guid.NewGuid(), "standup", Noon, Noon.AddMinutes(15));

        await store.SaveAsync(calendarEvent);

        Assert.True(await store.DeleteAsync(calendarEvent.Id));
        Assert.False(await store.DeleteAsync(calendarEvent.Id));
        Assert.Empty(await store.ForRangeAsync(Noon.AddDays(-1), Noon.AddDays(1)));
    }

    [Fact]
    public async Task InsightEventsRoundTripAndFilter()
    {
        var sink = new SqliteInsightSink(Insight);
        var reader = new SqliteInsightReader(Insight);

        await sink.RecordAsync(new InsightEvent(
            Guid.NewGuid(), Noon, PersonalInsightKinds.TasksCategory, PersonalInsightKinds.TaskPlanned,
            new Dictionary<string, string> { ["taskId"] = "abc" }));

        await sink.RecordAsync(new InsightEvent(
            Guid.NewGuid(), Noon.AddHours(1), PersonalInsightKinds.PomodoroCategory,
            PersonalInsightKinds.SessionCompleted, new Dictionary<string, string>(), Value: 25));

        var all = await Collect(reader, new InsightQuery(Noon.AddDays(-1), Noon.AddDays(1)));
        Assert.Equal(2, all.Count);

        var tasksOnly = await Collect(reader, new InsightQuery(
            Noon.AddDays(-1), Noon.AddDays(1), PersonalInsightKinds.TasksCategory));

        var planned = Assert.Single(tasksOnly);
        Assert.Equal("abc", planned.Tags["taskId"]);

        var sessions = await Collect(reader, new InsightQuery(
            Noon.AddDays(-1), Noon.AddDays(1), PersonalInsightKinds.PomodoroCategory));

        Assert.Equal(25, Assert.Single(sessions).Value);
    }

    [Fact]
    public async Task EventsOutsideTheRangeAreExcluded()
    {
        var sink = new SqliteInsightSink(Insight);
        var reader = new SqliteInsightReader(Insight);

        await sink.RecordAsync(new InsightEvent(
            Guid.NewGuid(), Noon.AddDays(-10), "tasks", "TaskPlanned", new Dictionary<string, string>()));

        Assert.Empty(await Collect(reader, new InsightQuery(Noon.AddDays(-1), Noon.AddDays(1))));
    }

    private static async Task<List<InsightEvent>> Collect(IInsightReader reader, InsightQuery query)
    {
        var events = new List<InsightEvent>();
        await foreach (var e in reader.QueryAsync(query)) events.Add(e);
        return events;
    }
}
