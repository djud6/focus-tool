using FocusTool.Personal;
using FocusTool.Personal.Storage;
using Microsoft.Data.Sqlite;

namespace FocusTool.Personal.Tests;

public class LineTaskExtractorTests
{
    [Theory]
    [InlineData("Essay intro 50m", "Essay intro", 50)]
    [InlineData("- Read chapter 3 (1h30)", "Read chapter 3", 90)]
    [InlineData("1.5h revise notes", "revise notes", 90)]
    [InlineData("[ ] Email professor - 10 min", "Email professor", 10)]
    [InlineData("2. Gym 1 hour", "Gym", 60)]
    public void ReadsTheTitleAndDuration(string line, string title, int minutes)
    {
        var draft = LineTaskExtractor.ParseLine(line);

        Assert.Equal(title, draft!.Title);
        Assert.Equal(minutes, draft.EstimateMinutes);
    }

    [Fact]
    public void ALineWithNoDurationHasNoEstimate()
    {
        var draft = LineTaskExtractor.ParseLine("Laundry");

        Assert.Equal("Laundry", draft!.Title);
        Assert.Null(draft.EstimateMinutes);
    }

    [Fact]
    public void NumbersInsideWordsAreNotDurations()
    {
        Assert.Equal("Read 3 chapters of COMP2m", LineTaskExtractor.ParseLine("Read 3 chapters of COMP2m")!.Title);
    }

    [Fact]
    public async Task BlankLinesAndBulletsAloneAreSkipped()
    {
        var result = await new LineTaskExtractor().ExtractAsync(new IntakeRequest("Essay 50m\n\n  - \nLaundry\n", []));

        Assert.Equal(["Essay", "Laundry"], result.Tasks.Select(t => t.Title));
        Assert.Equal(LineTaskExtractor.SourceName, result.Source);
    }

    [Fact]
    public async Task ItReadsTheTextButNotAttachmentsAndSaysSo()
    {
        var withPdf = new IntakeRequest("Essay 50m", [new IntakeAttachment("timetable.pdf", "application/pdf", [1])]);
        var extractor = new LineTaskExtractor();

        Assert.True(extractor.CanRead(withPdf));
        var result = await extractor.ExtractAsync(withPdf);

        Assert.Equal(["Essay"], result.Tasks.Select(t => t.Title));
        Assert.Empty(result.Events);
        Assert.Equal(LineTaskExtractor.AttachmentsNotRead, result.Notice);
    }

    [Fact]
    public async Task PlainTextHasNoNotice()
    {
        var result = await new LineTaskExtractor().ExtractAsync(new IntakeRequest("Essay 50m", []));

        Assert.Null(result.Notice);
    }
}

public class DayPlannerTests
{
    private static readonly TimeOnly Nine = new(9, 0);

    private static PlannerTask Task(string title, int minutes) => new(Guid.NewGuid(), title, minutes);

    private static string Describe(PlanResult result) =>
        string.Join(" | ", result.Blocks.Select(b => $"{b.Start:HH:mm}-{b.End:HH:mm} {b.Title}"));

    [Fact]
    public void SplitsATaskIntoFocusBlocksWithBreaks()
    {
        var result = DayPlanner.Plan(PlanSettings.Default, Nine, [], [Task("Essay", 50)]);

        Assert.Equal("09:00-09:25 Essay | 09:25-09:30 Short break | 09:30-09:55 Essay", Describe(result));
        Assert.Empty(result.Unplaced);
    }

    [Fact]
    public void WorksAroundAClassAndUsesItAsTheBreak()
    {
        var lecture = new PlanBlock(new TimeOnly(9, 20), new TimeOnly(10, 0), PlanBlockKind.Event, "Lecture");

        var result = DayPlanner.Plan(PlanSettings.Default, Nine, [lecture], [Task("Essay", 25)]);

        // 20 minutes before the lecture is enough for a block of its own, so the
        // task starts there and the lecture breaks it up.
        Assert.Equal("09:00-09:20 Essay | 09:20-10:00 Lecture | 10:00-10:05 Essay", Describe(result));
    }

    [Fact]
    public void ALongBreakComesEveryFourBlocks()
    {
        var result = DayPlanner.Plan(PlanSettings.Default, Nine, [], [Task("Revision", 125)]);

        Assert.Contains(result.Blocks, b => b.Title == "Long break" && b.Minutes == 15);
        Assert.Equal(4, result.Blocks.Count(b => b.Title == "Short break") + 1);
    }

    [Fact]
    public void WhatDoesNotFitIsReturnedRatherThanSqueezedIn()
    {
        var settings = PlanSettings.Default with { DayEnd = new TimeOnly(10, 0) };

        var result = DayPlanner.Plan(settings, Nine, [], [Task("Essay", 50), Task("Reading", 60)]);

        var unplaced = Assert.Single(result.Unplaced);
        Assert.Equal("Reading", unplaced.Title);
        Assert.True(result.Blocks.Max(b => b.End) <= new TimeOnly(10, 0));
    }

    [Fact]
    public void LunchIsKeptFreeAndADayNeverEndsOnABreak()
    {
        var settings = PlanSettings.Default with { LunchStart = new TimeOnly(9, 30) };

        var result = DayPlanner.Plan(settings, Nine, [], [Task("Essay", 25)]);

        Assert.Contains(result.Blocks, b => b.Kind == PlanBlockKind.Lunch);
        Assert.NotEqual(PlanBlockKind.Break, result.Blocks.Last().Kind);
    }

    [Fact]
    public void PlanningTodayStartsFromNow()
    {
        var result = DayPlanner.Plan(PlanSettings.Default, new TimeOnly(14, 5), [], [Task("Essay", 25)]);

        Assert.Equal(new TimeOnly(14, 5), result.Blocks[0].Start);
    }
}

public sealed class PlanningStorageTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "planning-tests-" + Guid.NewGuid());
    private PersonalDatabase _database = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        _database = new PersonalDatabase(Path.Combine(_directory, "personal.db"));
        await _database.InitialiseAsync();
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task ATaskKeepsItsEstimate()
    {
        var store = new SqliteTaskStore(_database);
        var task = new DailyTask(Guid.NewGuid(), new DateOnly(2026, 10, 28), "Essay", estimateMinutes: 50);

        await store.SaveAsync(task);

        Assert.Equal(50, (await store.GetAsync(task.Id))!.EstimateMinutes);
        Assert.Equal(50, task.WithStatus(DailyTaskStatus.Completed, null).EstimateMinutes);
    }

    [Fact]
    public async Task ADatabaseFromBeforeEstimatesGetsTheColumn()
    {
        var old = Path.Combine(_directory, "old.db");
        await using (var connection = new SqliteConnection($"Data Source={old}"))
        {
            await connection.OpenAsync();
            await using var create = connection.CreateCommand();
            create.CommandText =
                "CREATE TABLE task (id TEXT PRIMARY KEY, date TEXT NOT NULL, title TEXT NOT NULL, notes TEXT NULL, " +
                "status TEXT NOT NULL, completed_at_utc TEXT NULL, created_at_utc TEXT NULL);";
            await create.ExecuteNonQueryAsync();
        }

        var database = new PersonalDatabase(old);
        await database.InitialiseAsync();
        await database.InitialiseAsync();

        var store = new SqliteTaskStore(database);
        var task = new DailyTask(Guid.NewGuid(), new DateOnly(2026, 10, 28), "Essay", estimateMinutes: 25);
        await store.SaveAsync(task);
        Assert.Equal(25, (await store.GetAsync(task.Id))!.EstimateMinutes);
    }

    [Fact]
    public async Task ATaskKeepsItsDueDateThroughSavesAndStatusChanges()
    {
        var store = new SqliteTaskStore(_database);
        var due = new DateOnly(2026, 11, 6);
        var task = new DailyTask(Guid.NewGuid(), new DateOnly(2026, 10, 28), "Essay", estimateMinutes: 50, dueDate: due);

        await store.SaveAsync(task);
        Assert.Equal(due, (await store.GetAsync(task.Id))!.DueDate);

        await store.SaveAsync(task.WithStatus(DailyTaskStatus.Completed, null));
        Assert.Equal(due, (await store.GetAsync(task.Id))!.DueDate);
    }

    [Fact]
    public async Task ATaskWithNoDueDateReadsBackAsNone()
    {
        var store = new SqliteTaskStore(_database);
        var task = new DailyTask(Guid.NewGuid(), new DateOnly(2026, 10, 28), "Laundry");

        await store.SaveAsync(task);

        Assert.Null((await store.GetAsync(task.Id))!.DueDate);
    }

    [Fact]
    public async Task ADatabaseFromBeforeDueDatesGetsTheColumnAndKeepsItsTasks()
    {
        var old = Path.Combine(_directory, "before-due.db");
        var id = Guid.NewGuid();
        await using (var connection = new SqliteConnection($"Data Source={old}"))
        {
            await connection.OpenAsync();
            await using var create = connection.CreateCommand();
            create.CommandText =
                "CREATE TABLE task (id TEXT PRIMARY KEY, date TEXT NOT NULL, title TEXT NOT NULL, notes TEXT NULL, " +
                "status TEXT NOT NULL, completed_at_utc TEXT NULL, created_at_utc TEXT NULL, estimate_minutes INTEGER NULL);" +
                $"INSERT INTO task VALUES ('{id:N}', '2026-10-28', 'Old essay', NULL, 'Planned', NULL, NULL, 40);";
            await create.ExecuteNonQueryAsync();
        }

        var database = new PersonalDatabase(old);
        await database.InitialiseAsync();
        await database.InitialiseAsync();

        var store = new SqliteTaskStore(database);
        var existing = (await store.GetAsync(id))!;
        Assert.Equal(40, existing.EstimateMinutes);
        Assert.Null(existing.DueDate);

        var task = new DailyTask(Guid.NewGuid(), new DateOnly(2026, 10, 28), "Essay", dueDate: new DateOnly(2026, 11, 2));
        await store.SaveAsync(task);
        Assert.Equal(new DateOnly(2026, 11, 2), (await store.GetAsync(task.Id))!.DueDate);
    }

    [Fact]
    public async Task APlanIsReplacedWholeAndReadBackInOrder()
    {
        var store = new SqlitePlanStore(_database);
        var date = new DateOnly(2026, 10, 28);
        var taskId = Guid.NewGuid();

        await store.SaveAsync(date, [new PlanBlock(new TimeOnly(8, 0), new TimeOnly(9, 0), PlanBlockKind.Event, "Old")]);
        await store.SaveAsync(date,
        [
            new PlanBlock(new TimeOnly(9, 0), new TimeOnly(9, 25), PlanBlockKind.Focus, "Essay", taskId),
            new PlanBlock(new TimeOnly(9, 25), new TimeOnly(9, 30), PlanBlockKind.Break, "Short break"),
        ]);

        var blocks = await store.ForDateAsync(date);
        Assert.Equal(["Essay", "Short break"], blocks.Select(b => b.Title));
        Assert.Equal(taskId, blocks[0].TaskId);
    }

    [Fact]
    public async Task RecurringEventsSurviveARoundTrip()
    {
        var store = new SqliteRecurringEventStore(_database);
        var lecture = new RecurringEvent(Guid.NewGuid(), "COMP2 lecture", DayOfWeek.Tuesday, new TimeOnly(10, 0), new TimeOnly(11, 30));

        await store.SaveAsync(lecture);

        Assert.Equal(lecture, Assert.Single(await store.AllAsync()));
        Assert.True(await store.DeleteAsync(lecture.Id));
        Assert.Empty(await store.AllAsync());
    }
}
