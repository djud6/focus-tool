using FocusTool.Api.Enforcement;
using FocusTool.Core.Rules;
using FocusTool.Core.Storage;
using FocusTool.Enforcement.Storage;
using FocusTool.Time;
using Microsoft.Data.Sqlite;

namespace FocusTool.Api.Enforcement.Tests;

public sealed class StubClock : ITrustedClock
{
    public DateTimeOffset? Now { get; set; } = new DateTimeOffset(2026, 9, 15, 9, 0, 0, TimeSpan.Zero);

    public TrustedTimeStatus Status => new()
    {
        State = Now is null ? TrustedTimeState.Untrusted : TrustedTimeState.Trusted,
        NowUtc = Now
    };

    public DateTimeOffset? TryGetNowUtc() => Now;

    public Task<TrustedTimeStatus> SynchroniseAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Status);

    public void Advance(TimeSpan by) => Now = Now?.Add(by);
}

public class RuleProposalServiceTests : IAsyncLifetime
{
    private string _directory = string.Empty;
    private EnforcementDatabase _database = null!;
    private StubClock _clock = null!;
    private RuleProposalService _service = null!;

    public async Task InitializeAsync()
    {
        _directory = Path.Combine(Path.GetTempPath(), "focus-tool-api-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        _database = new EnforcementDatabase(Path.Combine(_directory, "state.db"));
        await _database.InitialiseAsync();

        _clock = new StubClock();
        _service = new RuleProposalService(
            new SqliteRuleStore(_database, _clock),
            new SqliteUnlockRequestStore(_database),
            _clock);
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
        return Task.CompletedTask;
    }

    private static Rule Blocked(string id, string pattern) =>
        new(id, RuleKind.Website, pattern, RuleTier.Blocked);

    private static Rule Scheduled(string id, string pattern, int startHour, int endHour) =>
        new(id, RuleKind.Website, pattern, RuleTier.Scheduled,
            [new TimeWindow(DayOfWeek.Wednesday, new TimeOnly(startHour, 0), new TimeOnly(endHour, 0))]);

    private async Task<string> CurrentVersionAsync() => (await _service.GetCurrentAsync()).Version;

    [Fact]
    public async Task ATighteningProposalAppliesImmediately()
    {
        var result = await _service.SubmitAsync(
            new RuleSet([Blocked("r1", "youtube.com")]),
            await CurrentVersionAsync());

        var applied = Assert.IsType<ProposalResult.Applied>(result);

        Assert.Equal(ChangeOutcome.Tightening, applied.Classification.Outcome);
        Assert.Single((await _service.GetCurrentAsync()).Rules);
        Assert.Empty(await _service.ListRequestsAsync());
    }

    [Fact]
    public async Task CreatingAPermanentRuleThroughTheApiIsRefused()
    {
        // Nothing may be made irreversible in the moment, so the tier is seeded by
        // the system and cannot be reached through a proposal.
        var result = await _service.SubmitAsync(
            new RuleSet([new Rule("p", RuleKind.Website, "adult.example", RuleTier.Permanent)]),
            await CurrentVersionAsync());

        var rejected = Assert.IsType<ProposalResult.Rejected>(result);

        Assert.Contains(rejected.Classification.Reasons, r => r.Kind == ChangeReasonKind.PermanentTierAssigned);
        Assert.Empty((await _service.GetCurrentAsync()).Rules);
    }

    [Fact]
    public async Task ASeededPermanentRuleCannotBeRemovedThroughTheApi()
    {
        var store = new SqliteRuleStore(_database, _clock);
        // Fully qualified: "FocusTool.Enforcement" and this project's own
        // "FocusTool.Api.Enforcement" would otherwise be ambiguous here.
        var seeded = await global::FocusTool.Enforcement.PermanentRuleSeeder.SeedAsync(store, ["adult.example"]);

        Assert.Equal(1, seeded);

        // Trying to remove the permanent rule.
        var result = await _service.SubmitAsync(RuleSet.Empty, await CurrentVersionAsync());

        var rejected = Assert.IsType<ProposalResult.Rejected>(result);

        Assert.Equal(ChangeOutcome.Forbidden, rejected.Classification.Outcome);
        Assert.Single((await _service.GetCurrentAsync()).Rules);
        Assert.Empty(await _service.ListRequestsAsync());
    }

    [Fact]
    public async Task ALooseningProposalBecomesAPendingRequestRatherThanApplying()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await CurrentVersionAsync());

        var result = await _service.SubmitAsync(RuleSet.Empty, await CurrentVersionAsync());

        var pending = Assert.IsType<ProposalResult.Pending>(result);

        Assert.Equal(ChangeOutcome.Loosening, pending.Classification.Outcome);
        Assert.Equal(0, pending.Request.ElapsedSeconds);

        // The rules themselves have not moved.
        Assert.Single((await _service.GetCurrentAsync()).Rules);
    }

    [Fact]
    public async Task ResubmittingTheSameProposalDoesNotRestartTheWait()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await CurrentVersionAsync());
        await _service.SubmitAsync(RuleSet.Empty, await CurrentVersionAsync());

        // Credited in steps, as the background ticker does. One three-day jump
        // would be clipped by the single-credit cap, which is the cap working.
        for (var i = 0; i < 6; i++)
        {
            _clock.Advance(TimeSpan.FromHours(12));
            await _service.ListRequestsAsync();
        }

        var again = await _service.SubmitAsync(RuleSet.Empty, await CurrentVersionAsync());
        var pending = Assert.IsType<ProposalResult.Pending>(again);

        Assert.Equal((long)TimeSpan.FromDays(3).TotalSeconds, pending.Request.ElapsedSeconds);
    }

    /// <summary>
    /// The brief's rule: any change to a pending request resets the clock. Without
    /// this, a request could be nudged toward something more appealing while the
    /// seven days kept running underneath it.
    /// </summary>
    [Fact]
    public async Task SubmittingADifferentProposalRestartsTheWaitFromZero()
    {
        await _service.SubmitAsync(
            new RuleSet([Blocked("r1", "youtube.com"), Blocked("r2", "reddit.com")]),
            await CurrentVersionAsync());

        await _service.SubmitAsync(
            new RuleSet([Blocked("r2", "reddit.com")]),
            await CurrentVersionAsync());

        _clock.Advance(TimeSpan.FromDays(6));
        await _service.ListRequestsAsync();

        // Now ask for something different: drop both instead of one.
        var changed = await _service.SubmitAsync(RuleSet.Empty, await CurrentVersionAsync());
        var pending = Assert.IsType<ProposalResult.Pending>(changed);

        Assert.Equal(0, pending.Request.ElapsedSeconds);
        Assert.Single(await _service.ListRequestsAsync());
    }

    [Fact]
    public async Task ReorderingRulesIsNotAnEditAndDoesNotRestartTheWait()
    {
        await _service.SubmitAsync(
            new RuleSet([Blocked("r1", "youtube.com"), Blocked("r2", "reddit.com")]),
            await CurrentVersionAsync());

        await _service.SubmitAsync(new RuleSet([Blocked("r2", "reddit.com")]), await CurrentVersionAsync());

        _clock.Advance(TimeSpan.FromDays(2));

        // Same rules, submitted in a different order.
        var reordered = await _service.SubmitAsync(
            new RuleSet([Blocked("r2", "reddit.com")]),
            await CurrentVersionAsync());

        var pending = Assert.IsType<ProposalResult.Pending>(reordered);

        Assert.Equal((long)TimeSpan.FromDays(2).TotalSeconds, pending.Request.ElapsedSeconds);
    }

    [Fact]
    public async Task OnceTheWaitIsServedResubmittingApplies()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await CurrentVersionAsync());
        await _service.SubmitAsync(RuleSet.Empty, await CurrentVersionAsync());

        // Seven days, credited in steps small enough that the cap never applies.
        for (var i = 0; i < 14; i++)
        {
            _clock.Advance(TimeSpan.FromHours(12));
            await _service.ListRequestsAsync();
        }

        var result = await _service.SubmitAsync(RuleSet.Empty, await CurrentVersionAsync());

        Assert.IsType<ProposalResult.Applied>(result);
        Assert.Empty((await _service.GetCurrentAsync()).Rules);
        Assert.Empty(await _service.ListRequestsAsync());
    }

    [Fact]
    public async Task TheWaitIsNotServedOneMinuteEarly()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await CurrentVersionAsync());
        await _service.SubmitAsync(RuleSet.Empty, await CurrentVersionAsync());

        for (var i = 0; i < 13; i++)
        {
            _clock.Advance(TimeSpan.FromHours(12));
            await _service.ListRequestsAsync();
        }

        _clock.Advance(TimeSpan.FromHours(11));

        var result = await _service.SubmitAsync(RuleSet.Empty, await CurrentVersionAsync());

        Assert.IsType<ProposalResult.Pending>(result);
        Assert.Single((await _service.GetCurrentAsync()).Rules);
    }

    [Fact]
    public async Task ClassifyingRecordsNothing()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await CurrentVersionAsync());

        var classification = await _service.ClassifyAsync(RuleSet.Empty);

        Assert.Equal(ChangeOutcome.Loosening, classification.Outcome);

        // Opening an edit screen and closing it must not start or reset anything.
        Assert.Empty(await _service.ListRequestsAsync());
    }

    [Fact]
    public async Task AbandoningARequestIsImmediate()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await CurrentVersionAsync());
        var pending = Assert.IsType<ProposalResult.Pending>(
            await _service.SubmitAsync(RuleSet.Empty, await CurrentVersionAsync()));

        Assert.True(await _service.AbandonRequestAsync(pending.Request.Id));
        Assert.Empty(await _service.ListRequestsAsync());
        Assert.False(await _service.AbandonRequestAsync(pending.Request.Id));
    }

    [Fact]
    public async Task TheCountdownPausesWhileTimeIsUntrusted()
    {
        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), await CurrentVersionAsync());
        await _service.SubmitAsync(RuleSet.Empty, await CurrentVersionAsync());

        _clock.Advance(TimeSpan.FromDays(1));
        await _service.ListRequestsAsync();

        var beforeOutage = (await _service.ListRequestsAsync()).Single().Request.ElapsedSeconds;

        _clock.Now = null;
        var duringOutage = (await _service.ListRequestsAsync()).Single().Request.ElapsedSeconds;

        Assert.Equal(beforeOutage, duringOutage);
        Assert.Equal((long)TimeSpan.FromDays(1).TotalSeconds, duringOutage);
    }

    /// <summary>
    /// Only a proposal that would actually be written can hit a version conflict.
    /// A loosening never reaches the store, so it becomes a pending request first.
    /// </summary>
    [Fact]
    public async Task AStaleVersionOnAnApplyingProposalIsReportedAsAConflict()
    {
        var stale = await CurrentVersionAsync();

        await _service.SubmitAsync(new RuleSet([Blocked("r1", "youtube.com")]), stale);

        // Another tightening, still holding the version from before the first save.
        var result = await _service.SubmitAsync(
            new RuleSet([Blocked("r1", "youtube.com"), Blocked("r2", "reddit.com")]),
            stale);

        Assert.IsType<ProposalResult.VersionConflict>(result);
    }

    [Fact]
    public async Task APendingRequestIsReclassifiedAgainstTheRulesAsTheyStandNow()
    {
        await _service.SubmitAsync(
            new RuleSet([Scheduled("r1", "reddit.com", 18, 22)]),
            await CurrentVersionAsync());

        // Ask to widen the window.
        await _service.SubmitAsync(
            new RuleSet([Scheduled("r1", "reddit.com", 14, 22)]),
            await CurrentVersionAsync());

        // Meanwhile, tighten further. The pending request now asks for even more
        // than it did when it was made, and the user should see the current answer.
        await _service.SubmitAsync(
            new RuleSet([Scheduled("r1", "reddit.com", 20, 22)]),
            await CurrentVersionAsync());

        var view = Assert.Single(await _service.ListRequestsAsync());

        Assert.Equal(ChangeOutcome.Loosening, view.Classification.Outcome);
        Assert.Contains(view.Classification.Reasons, r => r.Kind == ChangeReasonKind.TimeOpened);
    }
}
