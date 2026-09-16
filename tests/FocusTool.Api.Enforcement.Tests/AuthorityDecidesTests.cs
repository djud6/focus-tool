using FocusTool.Api.Enforcement;
using FocusTool.Core.Rules;
using FocusTool.Core.Storage;
using FocusTool.Enforcement.Storage;
using Microsoft.Data.Sqlite;

namespace FocusTool.Api.Enforcement.Tests;

/// <summary>An authority whose verdict the test sets directly.</summary>
internal sealed class ScriptedAuthority : IUnlockAuthority
{
    public bool Served { get; set; }
    public List<string> Calls { get; } = [];

    public Task OpenedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default)
    {
        Calls.Add("opened");
        return Task.CompletedTask;
    }

    public Task<PendingUnlockRequest> RefreshAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default)
    {
        Calls.Add("refresh");
        return Task.FromResult(request);
    }

    public Task<bool> IsServedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default)
    {
        Calls.Add("isServed");
        return Task.FromResult(Served);
    }

    public Task ConsumedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default)
    {
        Calls.Add("consumed");
        return Task.CompletedTask;
    }

    public Task AbandonedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default)
    {
        Calls.Add("abandoned");
        return Task.CompletedTask;
    }
}

/// <summary>
/// Proves the proposal service defers to the authority rather than to its own
/// cached countdown.
/// </summary>
public class AuthorityDecidesTests : IAsyncLifetime
{
    private string _directory = string.Empty;
    private EnforcementDatabase _database = null!;
    private StubClock _clock = null!;
    private ScriptedAuthority _authority = null!;
    private SqliteUnlockRequestStore _requests = null!;
    private RuleProposalService _service = null!;

    public async Task InitializeAsync()
    {
        _directory = Path.Combine(Path.GetTempPath(), "focus-tool-authority-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        _database = new EnforcementDatabase(Path.Combine(_directory, "state.db"));
        await _database.InitialiseAsync();

        _clock = new StubClock();
        _authority = new ScriptedAuthority();
        _requests = new SqliteUnlockRequestStore(_database);

        _service = new RuleProposalService(
            new SqliteRuleStore(_database, _clock),
            _requests,
            _clock,
            authority: _authority);
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
        return Task.CompletedTask;
    }

    private async Task<string> VersionAsync() => (await _service.GetCurrentAsync()).Version;

    private static Rule Blocked(string id, string pattern) => new(id, RuleKind.Website, pattern, RuleTier.Blocked);

    /// <summary>
    /// The case the whole refactor exists for. The locally cached countdown claims
    /// the wait is long over, but the authority says no. The authority wins.
    /// </summary>
    [Fact]
    public async Task ACachedCountdownSayingDoneDoesNotApplyWhenTheAuthorityDisagrees()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());
        var pending = Assert.IsType<ProposalResult.Pending>(
            await _service.SubmitAsync(RuleSet.Empty, await VersionAsync()));

        // Tamper with the local cache: claim a month has passed.
        await _requests.SaveAsync(pending.Request with { ElapsedSeconds = 30L * 24 * 60 * 60 });

        _authority.Served = false;
        var result = await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        Assert.IsType<ProposalResult.Pending>(result);
        Assert.Single((await _service.GetCurrentAsync()).Rules);
    }

    [Fact]
    public async Task WhenTheAuthorityConfirmsTheChangeAppliesAndIsSpent()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());
        await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        _authority.Served = true;
        var result = await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        Assert.IsType<ProposalResult.Applied>(result);
        Assert.Empty((await _service.GetCurrentAsync()).Rules);

        // Spent only after the local change succeeded.
        var consumedAt = _authority.Calls.LastIndexOf("consumed");
        var servedAt = _authority.Calls.LastIndexOf("isServed");
        Assert.True(consumedAt > servedAt);
    }

    [Fact]
    public async Task OpeningARequestTellsTheAuthority()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());
        await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        Assert.Contains("opened", _authority.Calls);
    }

    [Fact]
    public async Task AbandoningARequestTellsTheAuthority()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());
        var pending = Assert.IsType<ProposalResult.Pending>(
            await _service.SubmitAsync(RuleSet.Empty, await VersionAsync()));

        await _service.AbandonRequestAsync(pending.Request.Id);

        Assert.Contains("abandoned", _authority.Calls);
    }
}
