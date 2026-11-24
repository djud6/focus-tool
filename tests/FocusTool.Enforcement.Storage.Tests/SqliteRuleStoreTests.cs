using FocusTool.Core.Rules;
using FocusTool.Core.Storage;
using FocusTool.Enforcement.Storage;
using FocusTool.Time;
using Microsoft.Data.Sqlite;

namespace FocusTool.Enforcement.Storage.Tests;

/// <summary>A clock the test drives, standing in for the real trusted one.</summary>
public sealed class StubClock : ITrustedClock
{
    public DateTimeOffset? Now { get; set; }

    public TrustedTimeStatus Status => new()
    {
        State = Now is null ? TrustedTimeState.Untrusted : TrustedTimeState.Trusted,
        NowUtc = Now
    };

    public DateTimeOffset? TryGetNowUtc() => Now;

    public Task<TrustedTimeStatus> SynchroniseAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Status);
}

/// <summary>Gives each test its own database file and cleans it up afterwards.</summary>
public abstract class DatabaseTest : IAsyncLifetime
{
    private string _directory = string.Empty;

    protected EnforcementDatabase Database { get; private set; } = null!;

    protected StubClock Clock { get; } = new();

    public async Task InitializeAsync()
    {
        _directory = Path.Combine(Path.GetTempPath(), "focus-tool-db-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        Database = new EnforcementDatabase(Path.Combine(_directory, "state.db"));
        await Database.InitialiseAsync();
    }

    public Task DisposeAsync()
    {
        // The connection pool keeps handles open, which would block deletion.
        SqliteConnection.ClearAllPools();

        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }

        return Task.CompletedTask;
    }
}

public class SqliteRuleStoreTests : DatabaseTest
{
    private static TimeWindow Window(DayOfWeek day, int startHour, int endHour) =>
        new(day, new TimeOnly(startHour, 0), new TimeOnly(endHour, 0));

    private SqliteRuleStore Store() => new(Database, Clock);

    [Fact]
    public async Task AFreshDatabaseLoadsAnEmptyRuleSetWithAUsableVersion()
    {
        var snapshot = await Store().LoadAsync();

        Assert.Empty(snapshot.Rules);
        Assert.False(string.IsNullOrWhiteSpace(snapshot.Version));
        Assert.Null(snapshot.SavedAtUtc);
    }

    [Fact]
    public async Task SavingThenLoadingRoundTripsEveryFieldOfARule()
    {
        var store = Store();
        var before = await store.LoadAsync();

        var rules = new RuleSet([
            new Rule(
                "rule-1",
                RuleKind.Website,
                "reddit.com",
                RuleTier.Scheduled,
                [Window(DayOfWeek.Wednesday, 18, 22), Window(DayOfWeek.Saturday, 10, 14)],
                budgetMinutes: 90,
                safeSearch: true,
                createdAtUtc: new DateTimeOffset(2026, 3, 1, 8, 30, 0, TimeSpan.Zero)),
            new Rule("rule-2", RuleKind.Application, "steam.exe", RuleTier.Blocked),
            new Rule("rule-3", RuleKind.Website, "example-adult-site.com", RuleTier.Permanent),
            new Rule("rule-4", RuleKind.Website, "youtube.com", RuleTier.Blocked, youTubeChannels: ["@3blue1brown"])
        ]);

        await store.SaveAsync(rules, before.Version);

        var loaded = await store.LoadAsync();
        var reloaded = loaded.Rules.Rules.Single(r => r.Id == "rule-1");

        Assert.Equal(4, loaded.Rules.Count);
        Assert.Equal(["@3blue1brown"], loaded.Rules.Rules.Single(r => r.Id == "rule-4").YouTubeChannels.ToArray());
        Assert.Equal(RuleKind.Website, reloaded.Kind);
        Assert.Equal("reddit.com", reloaded.Pattern);
        Assert.Equal(RuleTier.Scheduled, reloaded.Tier);
        Assert.Equal(2, reloaded.Windows.Length);
        Assert.Equal(90, reloaded.BudgetMinutes);
        Assert.True(reloaded.SafeSearch);
        Assert.Equal(new DateTimeOffset(2026, 3, 1, 8, 30, 0, TimeSpan.Zero), reloaded.CreatedAtUtc);

        Assert.Equal(RuleTier.Permanent, loaded.Rules.StrictestTier(new TargetKey(RuleKind.Website, "example-adult-site.com")));
    }

    [Fact]
    public async Task AWindowCrossingMidnightSurvivesTheRoundTrip()
    {
        var store = Store();
        var before = await store.LoadAsync();

        var rules = new RuleSet([
            new Rule("r", RuleKind.Website, "news.example", RuleTier.Scheduled,
                [new TimeWindow(DayOfWeek.Friday, new TimeOnly(22, 0), new TimeOnly(2, 0))])
        ]);

        await store.SaveAsync(rules, before.Version);

        var window = (await store.LoadAsync()).Rules.Rules.Single().Windows.Single();

        Assert.True(window.WrapsMidnight);
        Assert.Equal(TimeSpan.FromHours(4), window.Duration);
    }

    [Fact]
    public async Task SavingWithAStaleVersionIsRefused()
    {
        var store = Store();
        var original = await store.LoadAsync();

        await store.SaveAsync(new RuleSet([new Rule("a", RuleKind.Website, "a.com", RuleTier.Blocked)]), original.Version);

        // A second writer still holding the version it read before the first save.
        var error = await Assert.ThrowsAsync<ConcurrentRuleModificationException>(() =>
            store.SaveAsync(new RuleSet([new Rule("b", RuleKind.Website, "b.com", RuleTier.Blocked)]), original.Version));

        Assert.Equal(original.Version, error.ExpectedVersion);
        Assert.NotEqual(original.Version, error.ActualVersion);

        // The refused write left nothing behind.
        var current = await store.LoadAsync();
        Assert.Equal("a", current.Rules.Rules.Single().Id);
    }

    [Fact]
    public async Task EachSaveIssuesANewVersion()
    {
        var store = Store();

        var first = await store.LoadAsync();
        var second = await store.SaveAsync(RuleSet.Empty, first.Version);
        var third = await store.SaveAsync(RuleSet.Empty, second.Version);

        Assert.NotEqual(first.Version, second.Version);
        Assert.NotEqual(second.Version, third.Version);
    }

    [Fact]
    public async Task TheTimestampIsRecordedWhenTimeIsTrusted()
    {
        Clock.Now = new DateTimeOffset(2026, 9, 15, 13, 0, 0, TimeSpan.Zero);

        var store = Store();
        var before = await store.LoadAsync();

        var saved = await store.SaveAsync(RuleSet.Empty, before.Version);

        Assert.Equal(Clock.Now, saved.SavedAtUtc);
        Assert.Equal(Clock.Now, (await store.LoadAsync()).SavedAtUtc);
    }

    /// <summary>
    /// Tightening is allowed while time is untrusted, because refusing to let
    /// someone restrict themselves harder would be the wrong way to fail. The
    /// revision is then genuinely undated, and says so rather than borrowing a
    /// number from the system clock.
    /// </summary>
    [Fact]
    public async Task TheTimestampIsNullWhenTimeIsUntrusted()
    {
        Clock.Now = null;

        var store = Store();
        var before = await store.LoadAsync();

        var saved = await store.SaveAsync(RuleSet.Empty, before.Version);

        Assert.Null(saved.SavedAtUtc);
    }

    [Fact]
    public async Task RevisionsAreKeptSoHistoryIsAvailable()
    {
        var store = Store();

        var version = (await store.LoadAsync()).Version;
        for (var i = 0; i < 3; i++)
        {
            var rules = new RuleSet([new Rule($"r{i}", RuleKind.Website, $"site{i}.com", RuleTier.Blocked)]);
            version = (await store.SaveAsync(rules, version)).Version;
        }

        var history = await store.HistoryAsync();

        // Three saves plus the seeded empty revision, newest first.
        Assert.Equal(4, history.Count);
        Assert.Equal("r2", history[0].Rules.Rules.Single().Id);
        Assert.Empty(history[3].Rules);
    }

    [Fact]
    public async Task StateSurvivesReopeningTheDatabase()
    {
        var store = Store();
        var before = await store.LoadAsync();

        await store.SaveAsync(
            new RuleSet([new Rule("kept", RuleKind.Website, "youtube.com", RuleTier.Blocked)]),
            before.Version);

        // A new store and a new connection, as after a service restart.
        var reopened = new SqliteRuleStore(new EnforcementDatabase(Database.DatabasePath), Clock);

        Assert.Equal("kept", (await reopened.LoadAsync()).Rules.Rules.Single().Id);
    }
}

public class SqliteTimeAnchorStoreTests : DatabaseTest
{
    [Fact]
    public async Task NothingIsStoredUntilSomethingIsSaved()
    {
        var store = new SqliteTimeAnchorStore(Database);

        Assert.Null(await store.LoadHighWaterUtcAsync());
    }

    [Fact]
    public async Task TheHighWaterMarkRoundTrips()
    {
        var store = new SqliteTimeAnchorStore(Database);
        var instant = new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

        await store.SaveHighWaterUtcAsync(instant);

        Assert.Equal(instant, await store.LoadHighWaterUtcAsync());
    }

    /// <summary>
    /// The clock already refuses backward readings. This is the same rule expressed
    /// again at the only place the value is written, so that a bug upstream cannot
    /// quietly undo it.
    /// </summary>
    [Fact]
    public async Task TheHighWaterMarkCannotBeMovedBackwards()
    {
        var store = new SqliteTimeAnchorStore(Database);
        var later = new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

        await store.SaveHighWaterUtcAsync(later);
        await store.SaveHighWaterUtcAsync(later.AddDays(-30));

        Assert.Equal(later, await store.LoadHighWaterUtcAsync());
    }

    [Fact]
    public async Task TheHighWaterMarkMovesForward()
    {
        var store = new SqliteTimeAnchorStore(Database);
        var first = new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

        await store.SaveHighWaterUtcAsync(first);
        await store.SaveHighWaterUtcAsync(first.AddHours(6));

        Assert.Equal(first.AddHours(6), await store.LoadHighWaterUtcAsync());
    }
}
