using System.Diagnostics;
using System.Text;
using FocusTool.Api.Enforcement;
using FocusTool.Contracts.Insight;
using FocusTool.Core.Rules;
using FocusTool.Core.Storage;
using FocusTool.Enforcement.Storage;
using Microsoft.Data.Sqlite;

namespace FocusTool.Api.Enforcement.Tests;

internal sealed class RecordingSink : IInsightSink
{
    public List<InsightEvent> Events { get; } = [];

    public ValueTask RecordAsync(InsightEvent insightEvent, CancellationToken cancellationToken = default)
    {
        Events.Add(insightEvent);
        return ValueTask.CompletedTask;
    }
}

public class CommitmentLockTests : IAsyncLifetime
{
    private const string Code = "correct-horse-battery";

    private string _directory = string.Empty;
    private EnforcementDatabase _database = null!;
    private StubClock _clock = null!;
    private RecordingSink _sink = null!;
    private CommitmentLockService _locks = null!;

    public async Task InitializeAsync()
    {
        _directory = Path.Combine(Path.GetTempPath(), "focus-tool-lock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        _database = new EnforcementDatabase(Path.Combine(_directory, "state.db"));
        await _database.InitialiseAsync();

        _clock = new StubClock();
        _sink = new RecordingSink();
        _locks = new CommitmentLockService(new SqliteLockStore(_database), _clock, _sink);
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
        return Task.CompletedTask;
    }

    [Fact]
    public async Task NoCodeIsSetOnAFreshInstall()
    {
        var status = await _locks.GetStatusAsync();

        Assert.False(status.CodeIsSet);
        Assert.False(status.EditWindowOpen);

        // Editing is open before the first lock, because nothing is being protected
        // yet and the tool has to be configurable.
        Assert.True(await _locks.IsEditingOpenAsync());
    }

    [Fact]
    public async Task ACodeCanBeSetOnAFreshInstallAndThenVerifies()
    {
        Assert.Equal(SetCodeResult.Set, await _locks.SetCodeAsync(Code));

        Assert.True(await _locks.AttemptAsync(Code));
        Assert.True((await _locks.GetStatusAsync()).CodeIsSet);
    }

    [Fact]
    public async Task TheWrongCodeIsRejected()
    {
        await _locks.SetCodeAsync(Code);

        Assert.False(await _locks.AttemptAsync("not-the-code-at-all"));
    }

    /// <summary>
    /// Returning false rather than true or an error matters: any other answer would
    /// tell a caller whether a code exists, which the brief says must not leak.
    /// </summary>
    [Fact]
    public async Task AnAttemptAgainstNoCodeIsRejectedRatherThanAccepted()
    {
        Assert.False(await _locks.AttemptAsync("anything"));
        Assert.False(await _locks.AttemptAsync(null));
    }

    [Fact]
    public async Task TheCodeIsNotRecoverableFromWhatIsStored()
    {
        await _locks.SetCodeAsync(Code);

        var stored = await new SqliteLockStore(_database).LoadAsync();

        Assert.NotNull(stored.Hash);
        Assert.NotNull(stored.Salt);

        // Neither the code nor any prefix of it appears in the stored bytes.
        var hashText = Encoding.UTF8.GetString(stored.Hash!);
        Assert.DoesNotContain(Code, hashText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Code[..6], hashText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TheSameCodeStoredTwiceProducesDifferentBytes()
    {
        await _locks.SetCodeAsync(Code);
        var first = (await new SqliteLockStore(_database).LoadAsync()).Hash!;

        // Reset so a second code can be set, then set the same one again.
        await new SqliteLockStore(_database).SaveAsync(LockState.Unset);
        await _locks.SetCodeAsync(Code);
        var second = (await new SqliteLockStore(_database).LoadAsync()).Hash!;

        // A fresh salt each time, so identical codes do not produce identical
        // stored values and cannot be compared across installs.
        Assert.NotEqual(first, second);
    }

    /// <summary>
    /// A fast rejection would say the comparison never ran, which distinguishes
    /// "no code set" from "wrong code". The brief requires that a failure reveals
    /// nothing about how close it was, and that includes how quickly it failed.
    /// </summary>
    [Fact]
    public async Task EveryAttemptTakesTheSameMinimumTime()
    {
        var unsetElapsed = await TimeAttempt("anything");

        await _locks.SetCodeAsync(Code);

        var wrongElapsed = await TimeAttempt("wrong");
        var rightElapsed = await TimeAttempt(Code);

        var floor = CommitmentLockService.UniformResponseTime - TimeSpan.FromMilliseconds(60);

        Assert.True(unsetElapsed >= floor, $"unset returned in {unsetElapsed}");
        Assert.True(wrongElapsed >= floor, $"wrong code returned in {wrongElapsed}");
        Assert.True(rightElapsed >= floor, $"correct code returned in {rightElapsed}");
    }

    [Fact]
    public async Task AFailedAttemptRecordsATimestampAndNothingElse()
    {
        await _locks.SetCodeAsync(Code);
        await _locks.AttemptAsync("wrong");

        var recorded = Assert.Single(_sink.Events);

        Assert.Equal("CodeAttemptFailed", recorded.Kind);
        Assert.Empty(recorded.Tags);
        Assert.Null(recorded.Value);
    }

    [Fact]
    public async Task ASuccessfulAttemptRecordsNothing()
    {
        await _locks.SetCodeAsync(Code);
        await _locks.AttemptAsync(Code);

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public async Task AShortCodeIsRefused()
    {
        Assert.Equal(SetCodeResult.TooShort, await _locks.SetCodeAsync("short"));
        Assert.False((await _locks.GetStatusAsync()).CodeIsSet);
    }

    [Fact]
    public async Task OnceLockedANewCodeCannotBeSetWithoutAnEditWindow()
    {
        await _locks.SetCodeAsync(Code);

        Assert.Equal(SetCodeResult.NoEditWindow, await _locks.SetCodeAsync("a-different-code"));

        // The original still stands.
        Assert.True(await _locks.AttemptAsync(Code));
    }

    [Fact]
    public async Task AnEditWindowOpensAndThenExpires()
    {
        await _locks.SetCodeAsync(Code);
        await _locks.OpenEditWindowAsync();

        Assert.True((await _locks.GetStatusAsync()).EditWindowOpen);

        _clock.Advance(CommitmentLockService.EditWindowDuration + TimeSpan.FromMinutes(1));

        Assert.False((await _locks.GetStatusAsync()).EditWindowOpen);
        Assert.Equal(SetCodeResult.NoEditWindow, await _locks.SetCodeAsync("a-different-code"));
    }

    [Fact]
    public async Task SettingANewCodeClosesTheWindowImmediately()
    {
        await _locks.SetCodeAsync(Code);
        await _locks.OpenEditWindowAsync();

        Assert.Equal(SetCodeResult.Set, await _locks.SetCodeAsync("the-replacement-code"));

        var status = await _locks.GetStatusAsync();

        Assert.False(status.EditWindowOpen);
        Assert.True(await _locks.AttemptAsync("the-replacement-code"));
    }

    /// <summary>
    /// Without trusted time the window cannot be shown to be open, so it counts as
    /// closed. Failing toward locked is the right direction.
    /// </summary>
    [Fact]
    public async Task AnEditWindowIsTreatedAsClosedWhileTimeIsUntrusted()
    {
        await _locks.SetCodeAsync(Code);
        await _locks.OpenEditWindowAsync();

        _clock.Now = null;

        Assert.False((await _locks.GetStatusAsync()).EditWindowOpen);
        Assert.False(await _locks.IsEditingOpenAsync());
    }

    private async Task<TimeSpan> TimeAttempt(string? code)
    {
        var stopwatch = Stopwatch.StartNew();
        await _locks.AttemptAsync(code);
        return stopwatch.Elapsed;
    }
}

public class EditWindowAndProposalsTests : IAsyncLifetime
{
    private string _directory = string.Empty;
    private EnforcementDatabase _database = null!;
    private StubClock _clock = null!;
    private CommitmentLockService _locks = null!;
    private RuleProposalService _service = null!;

    public async Task InitializeAsync()
    {
        _directory = Path.Combine(Path.GetTempPath(), "focus-tool-window-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        _database = new EnforcementDatabase(Path.Combine(_directory, "state.db"));
        await _database.InitialiseAsync();

        _clock = new StubClock();
        _locks = new CommitmentLockService(new SqliteLockStore(_database), _clock, new RecordingSink());

        _service = new RuleProposalService(
            new SqliteRuleStore(_database, _clock),
            new SqliteUnlockRequestStore(_database),
            _clock,
            _locks);
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
        return Task.CompletedTask;
    }

    private async Task<string> VersionAsync() => (await _service.GetCurrentAsync()).Version;

    private static Rule Blocked(string id, string pattern) => new(id, RuleKind.Website, pattern, RuleTier.Blocked);

    [Fact]
    public async Task ServingTheWaitOpensAnEditWindow()
    {
        await _locks.SetCodeAsync("the-first-code");

        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());
        await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        for (var i = 0; i < 14; i++)
        {
            _clock.Advance(TimeSpan.FromHours(12));
            await _service.ListRequestsAsync();
        }

        await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        Assert.True((await _locks.GetStatusAsync()).EditWindowOpen);
    }

    [Fact]
    public async Task WhileTheWindowIsOpenALooseningAppliesWithoutWaiting()
    {
        await _locks.SetCodeAsync("the-first-code");
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());

        await _locks.OpenEditWindowAsync();

        var result = await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        Assert.IsType<ProposalResult.Applied>(result);
        Assert.Empty((await _service.GetCurrentAsync()).Rules);
        Assert.Empty(await _service.ListRequestsAsync());
    }

    /// <summary>
    /// The one thing no window ever reopens. Permanent means permanent, and an
    /// edit window is not a general amnesty.
    /// </summary>
    [Fact]
    public async Task ThePermanentTierStaysForbiddenEvenInsideAnEditWindow()
    {
        await global::FocusTool.Enforcement.PermanentRuleSeeder.SeedAsync(
            new SqliteRuleStore(_database, _clock), ["adult.example"]);

        await _locks.SetCodeAsync("the-first-code");
        await _locks.OpenEditWindowAsync();

        var result = await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        Assert.IsType<ProposalResult.Rejected>(result);
        Assert.Single((await _service.GetCurrentAsync()).Rules);
    }

    [Fact]
    public async Task OnceTheWindowClosesTheWaitAppliesAgain()
    {
        await _locks.SetCodeAsync("the-first-code");
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await VersionAsync());

        await _locks.OpenEditWindowAsync();
        _clock.Advance(CommitmentLockService.EditWindowDuration + TimeSpan.FromMinutes(1));

        var result = await _service.SubmitAsync(RuleSet.Empty, await VersionAsync());

        Assert.IsType<ProposalResult.Pending>(result);
    }
}
