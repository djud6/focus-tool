using FocusTool.Api.Enforcement;
using FocusTool.Core.Rules;
using FocusTool.Enforcement.Storage;
using Microsoft.Data.Sqlite;

namespace FocusTool.Api.Enforcement.Tests;

/// <summary>
/// Proves the proposal service actually writes the events the scoreboard counts.
/// </summary>
/// <remarks>
/// These exist because of a real gap. The unlock events were defined and the
/// scoreboard counted them, but nothing ever recorded them, so the reliance line
/// would have read zero for unlock requests indefinitely. A counter that silently
/// reads zero looks exactly like a good week, which is why each event gets a test.
/// </remarks>
public class ProposalInsightTests : IAsyncLifetime
{
    private string _directory = string.Empty;
    private EnforcementDatabase _database = null!;
    private StubClock _clock = null!;
    private RecordingSink _sink = null!;
    private RuleProposalService _service = null!;

    public async Task InitializeAsync()
    {
        _directory = Path.Combine(Path.GetTempPath(), "focus-tool-events-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        _database = new EnforcementDatabase(Path.Combine(_directory, "state.db"));
        await _database.InitialiseAsync();

        _clock = new StubClock();
        _sink = new RecordingSink();

        _service = new RuleProposalService(
            new SqliteRuleStore(_database, _clock),
            new SqliteUnlockRequestStore(_database),
            _clock,
            commitmentLock: null,
            insight: _sink);
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
        return Task.CompletedTask;
    }

    private async Task<string> VersionAsync() => (await _service.GetCurrentAsync()).Version;

    private static Rule Blocked(string id, string pattern) => new(id, RuleKind.Website, pattern, RuleTier.Blocked);

    private string[] Kinds() => _sink.Events.Select(e => e.Kind).ToArray();

    [Fact]
    public async Task TighteningIsRecorded()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());

        Assert.Equal(["RulesTightened"], Kinds());
        Assert.All(_sink.Events, e => Assert.Equal("enforcement", e.Category));
    }

    [Fact]
    public async Task SavingTheSameRulesRecordsNothing()
    {
        await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public async Task OpeningAnUnlockRequestIsRecorded()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());
        _sink.Events.Clear();

        await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        Assert.Equal(["UnlockRequested"], Kinds());
    }

    /// <summary>
    /// Tweaking a request is one urge, not several. Counting each edit as a new
    /// request would inflate the reliance figure.
    /// </summary>
    [Fact]
    public async Task ReplacingARequestIsRecordedAsAnEditNotANewRequest()
    {
        await _service.SubmitAsync(
            new RuleSet([Blocked("r1", "youtube.com"), Blocked("r2", "reddit.com")]),
            await VersionAsync());

        await _service.SubmitAsync(new RuleSet([Blocked("r2", "reddit.com")]), await VersionAsync());
        _sink.Events.Clear();

        await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        Assert.Equal(["UnlockRequestEdited"], Kinds());
    }

    [Fact]
    public async Task ResubmittingTheSameRequestRecordsNothing()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());
        await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());
        _sink.Events.Clear();

        await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public async Task AbandoningIsRecorded()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());
        var pending = Assert.IsType<ProposalResult.Pending>(
            await _service.SubmitAsync(RuleSet.Empty, await VersionAsync()));
        _sink.Events.Clear();

        await _service.AbandonRequestAsync(pending.Request.Id);

        Assert.Equal(["UnlockRequestAbandoned"], Kinds());
    }

    [Fact]
    public async Task AbandoningSomethingThatIsNotThereRecordsNothing()
    {
        await _service.AbandonRequestAsync(Guid.NewGuid());

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public async Task ServingTheWaitIsRecordedAsCompleted()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());
        await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        for (var i = 0; i < 14; i++)
        {
            _clock.Advance(TimeSpan.FromHours(12));
            await _service.ListRequestsAsync();
        }

        _sink.Events.Clear();

        await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        Assert.Equal(["UnlockRequestCompleted"], Kinds());
    }

    [Fact]
    public async Task AForbiddenChangeIsRecorded()
    {
        await _service.SubmitAsync(
            new RuleSet([new Rule("p", RuleKind.Website, "adult.example", RuleTier.Permanent)]),
            await VersionAsync());

        Assert.Equal(["ForbiddenChangeRejected"], Kinds());
    }

    [Fact]
    public async Task NothingIsRecordedWhileTimeIsUntrusted()
    {
        _clock.Now = null;

        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());

        Assert.Empty(_sink.Events);
    }
}
