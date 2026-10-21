using FocusTool.Api.Enforcement;
using FocusTool.Core.Breaks;
using FocusTool.Core.Rules;
using FocusTool.Enforcement.Storage;
using Microsoft.Data.Sqlite;

namespace FocusTool.Api.Enforcement.Tests;

/// <summary>
/// Rule changes that loosen wait until the next morning, then apply on their own.
/// </summary>
public class MorningUnlockTests : IAsyncLifetime
{
    private string _directory = string.Empty;
    private EnforcementDatabase _database = null!;
    private readonly ManualMonotonicClock _monotonic = new();
    private readonly ManualScheduleClock _schedule = new();
    private readonly StubClock _trusted = new() { Now = null };
    private readonly RecordingSink _sink = new();

    public async Task InitializeAsync()
    {
        _directory = Path.Combine(Path.GetTempPath(), "focus-tool-morning-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _database = new EnforcementDatabase(Path.Combine(_directory, "state.db"));
        await _database.InitialiseAsync();
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
        return Task.CompletedTask;
    }

    private RuleProposalService Service()
    {
        var requests = new SqliteUnlockRequestStore(_database);
        var authority = new MorningUnlockAuthority(
            new SqliteUnlockWaitStore(_database), requests, _monotonic, _trusted, _schedule);

        return new RuleProposalService(
            new SqliteRuleStore(_database, _trusted), requests, _trusted, insight: _sink, authority: authority);
    }

    private static Rule Blocked(string pattern) => new($"r-{pattern}", RuleKind.Website, pattern, RuleTier.Blocked);

    /// <summary>Blocks youtube.com, then asks to remove the block again.</summary>
    private async Task AskToUnblockAsync()
    {
        var service = Service();
        var start = await service.GetCurrentAsync();
        var blocked = await service.SubmitAsync(new RuleSet([Blocked("youtube.com")]), start.Version);
        var snapshot = Assert.IsType<ProposalResult.Applied>(blocked).Snapshot;

        Assert.IsType<ProposalResult.Pending>(await service.SubmitAsync(RuleSet.Empty, snapshot.Version));
    }

    private void Pass(TimeSpan time)
    {
        _monotonic.Advance(time);
        _schedule.Utc += time;
    }

    [Fact]
    public async Task ALooseningAppliesOnItsOwnTheNextMorning()
    {
        await AskToUnblockAsync();

        Assert.Equal(0, await Service().ApplyServedAsync());

        Pass(NextMorning.After(_schedule.Local) - _schedule.Local);
        Assert.Equal(1, await Service().ApplyServedAsync());

        Assert.Empty((await Service().GetCurrentAsync()).Rules);
        Assert.Empty(await Service().ListRequestsAsync());
    }

    [Fact]
    public async Task MovingTheClockToTheMorningIsNotEnough()
    {
        await AskToUnblockAsync();

        // The clock alone: the machine's timer has not moved.
        _schedule.Utc += NextMorning.After(_schedule.Local) - _schedule.Local;

        Assert.Equal(0, await Service().ApplyServedAsync());
        Assert.Single((await Service().GetCurrentAsync()).Rules);
    }

    [Fact]
    public async Task ARequestLeftBehindByTighteningSinceIsNotApplied()
    {
        await AskToUnblockAsync();

        // Tightened after asking. Applying the old request now would undo this too.
        var service = Service();
        var current = await service.GetCurrentAsync();
        await service.SubmitAsync(current.Rules.With(Blocked("reddit.com")), current.Version);

        Pass(NextMorning.After(_schedule.Local) - _schedule.Local);

        Assert.Equal(0, await Service().ApplyServedAsync());
        Assert.Equal(2, (await Service().GetCurrentAsync()).Rules.Count);
    }
}
