using FocusTool.Api.Enforcement;
using FocusTool.Core.Breaks;
using FocusTool.Enforcement;
using FocusTool.Enforcement.Storage;
using FocusTool.Time;
using Microsoft.Data.Sqlite;

namespace FocusTool.Api.Enforcement.Tests;

internal sealed class ManualScheduleClock : IScheduleClock
{
    public DateTimeOffset Utc { get; set; } = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

    public ScheduleReading Now() => new(Utc, FromTrustedSource: true);

    public DateTime Local => Utc.ToLocalTime().DateTime;
}

/// <summary>
/// Breaks against a real SQLite store. Each call builds a fresh service over the same
/// database, so every test also proves the state survives a service restart.
/// </summary>
public class BreakServiceTests : IAsyncLifetime
{
    private string _directory = string.Empty;
    private EnforcementDatabase _database = null!;
    private readonly ManualMonotonicClock _monotonic = new();
    private readonly ManualScheduleClock _schedule = new();
    private readonly StubClock _trusted = new() { Now = null };
    private readonly RecordingSink _sink = new();

    public async Task InitializeAsync()
    {
        _directory = Path.Combine(Path.GetTempPath(), "focus-tool-breaks-" + Guid.NewGuid().ToString("N"));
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

    private BreakService Service() => new(new SqliteBreakStore(_database), _monotonic, _trusted, _schedule, _sink);

    /// <summary>Moves both the machine timer and the clock on, as real time does.</summary>
    private void Pass(TimeSpan time)
    {
        _monotonic.Advance(time);
        _schedule.Utc += time;
    }

    private async Task<BreakStatus> AcceptedAsync(string reason = "tired", int? minutes = null)
    {
        var result = await Service().RequestAsync(reason, minutes);
        return Assert.IsType<BreakRequestResult.Accepted>(result).Status;
    }

    private async Task TakeAndFinishAsync()
    {
        var status = await AcceptedAsync();
        if (status.WaitRemaining is { } wait)
        {
            // The service notices a served wait when it is next asked, which the
            // ticker does every fifteen seconds; the break runs from then.
            Pass(wait);
            Assert.Equal(BreakState.Active, (await Service().GetAsync()).State);
        }

        Pass(TimeSpan.FromMinutes(30));
        Assert.Equal(BreakState.Idle, (await Service().GetAsync()).State);
    }

    private bool Recorded(string kind) => _sink.Events.Any(e => e.Kind == kind);

    [Fact]
    public async Task TheFirstBreakStartsAtOnceAndLastsThirtyMinutes()
    {
        var status = await AcceptedAsync();

        Assert.Equal(BreakState.Active, status.State);
        Assert.Equal(TimeSpan.FromMinutes(30), status.Remaining);
        Assert.True(await Service().IsBreakActiveAsync());
    }

    [Fact]
    public async Task ABreakEndsOnItsOwn()
    {
        await AcceptedAsync();

        Pass(TimeSpan.FromMinutes(29));
        Assert.True(await Service().IsBreakActiveAsync());

        Pass(TimeSpan.FromMinutes(1));
        Assert.False(await Service().IsBreakActiveAsync());
        Assert.True(Recorded(EnforcementInsightKinds.BreakEnded));
    }

    [Fact]
    public async Task TheSecondBreakWaitsTenMinutes()
    {
        await TakeAndFinishAsync();

        var status = await AcceptedAsync();
        Assert.Equal(BreakState.Waiting, status.State);
        Assert.Equal(TimeSpan.FromMinutes(10), status.WaitRemaining);

        Pass(TimeSpan.FromMinutes(9));
        Assert.Equal(BreakState.Waiting, (await Service().GetAsync()).State);

        Pass(TimeSpan.FromMinutes(1));
        Assert.Equal(BreakState.Active, (await Service().GetAsync()).State);
    }

    [Fact]
    public async Task TheWaitGrowsWithEachBreakThatWeek()
    {
        int?[] expected = [0, 10, 30, 40, 60, 120, 120, 120, null];

        for (var taken = 0; taken < expected.Length; taken++)
        {
            Assert.Equal(expected[taken], (await Service().GetAsync()).NextWaitMinutes);
            if (taken < expected.Length - 1) await TakeAndFinishAsync();
        }
    }

    [Fact]
    public async Task AskingAgainWhileWaitingOrOnABreakIsRefused()
    {
        await AcceptedAsync();

        Assert.IsType<BreakRequestResult.Busy>(await Service().RequestAsync("more", null));
    }

    [Fact]
    public async Task ABreakCanBeShorterButNeverLonger()
    {
        Assert.IsType<BreakRequestResult.Invalid>(await Service().RequestAsync("tired", 31));

        var status = await AcceptedAsync(minutes: 15);
        Assert.Equal(TimeSpan.FromMinutes(15), status.Remaining);
    }

    [Fact]
    public async Task AReasonIsRequired()
    {
        Assert.IsType<BreakRequestResult.Invalid>(await Service().RequestAsync("  ", null));
    }

    [Fact]
    public async Task ARestartEndsARunningBreak()
    {
        await AcceptedAsync();

        // The machine cannot tell how long it was off, so the break must not go on.
        _monotonic.RebootAndRunFor(TimeSpan.FromMinutes(2));

        Assert.False(await Service().IsBreakActiveAsync());
        Assert.True(Recorded(EnforcementInsightKinds.BreakEndedByRestart));
    }

    [Fact]
    public async Task ARestartDuringTheWaitKeepsWaiting()
    {
        await TakeAndFinishAsync();
        await AcceptedAsync();

        // Only the time since boot is credited, which can only make the wait longer.
        _monotonic.RebootAndRunFor(TimeSpan.FromMinutes(4));
        var status = await Service().GetAsync();

        Assert.Equal(BreakState.Waiting, status.State);
        Assert.Equal(TimeSpan.FromMinutes(6), status.WaitRemaining);
    }

    [Fact]
    public async Task CancellingTheWaitIsRecordedAndCostsNothingMore()
    {
        await TakeAndFinishAsync();
        await AcceptedAsync();

        await Service().CancelCurrentAsync();

        var status = await Service().GetAsync();
        Assert.Equal(BreakState.Idle, status.State);
        Assert.Equal(1, status.TakenInLastSevenDays);
        Assert.True(Recorded(EnforcementInsightKinds.BreakCancelledDuringWait));
    }

    [Fact]
    public async Task BreaksDropOffTheCountAfterSevenDays()
    {
        await TakeAndFinishAsync();
        Assert.Equal(1, (await Service().GetAsync()).TakenInLastSevenDays);

        Pass(TimeSpan.FromDays(7));
        Assert.Equal(0, (await Service().GetAsync()).TakenInLastSevenDays);
    }

    [Fact]
    public async Task ANextMorningWaitNeedsTheMorningAndTheMachineTimer()
    {
        // Every wait the next morning: stricter everywhere, so it applies at once.
        Assert.IsType<BreakSettingsResult.Applied>(
            await Service().ChangeSettingsAsync(new BreakSettings(30, [null])));

        var status = await AcceptedAsync();
        Assert.Equal(BreakState.Waiting, status.State);

        // Moving only the clock to the morning does not serve it.
        var morning = NextMorning.After(_schedule.Local);
        _schedule.Utc += morning - _schedule.Local;
        Assert.Equal(BreakState.Waiting, (await Service().GetAsync()).State);

        _monotonic.Advance(NextMorning.AtLeast);
        Assert.Equal(BreakState.Active, (await Service().GetAsync()).State);
    }

    [Fact]
    public async Task StricterSettingsApplyAtOnceAndLooserOnesWaitUntilMorning()
    {
        Assert.IsType<BreakSettingsResult.Applied>(
            await Service().ChangeSettingsAsync(new BreakSettings(20, [5, 10, 30, 40, 60, 120, 120, 120, null])));
        Assert.Equal(20, (await Service().GetAsync()).Settings.LengthMinutes);

        var pending = Assert.IsType<BreakSettingsResult.Pending>(
            await Service().ChangeSettingsAsync(new BreakSettings(45, [5])));
        Assert.Equal(20, (await Service().GetAsync()).Settings.LengthMinutes);

        Pass(pending.EffectiveAtLocal - _schedule.Local);
        Assert.Equal(45, (await Service().GetAsync()).Settings.LengthMinutes);
    }

    [Fact]
    public async Task AnInvalidSettingIsRefused()
    {
        Assert.IsType<BreakSettingsResult.Invalid>(await Service().ChangeSettingsAsync(new BreakSettings(2, [0])));
    }

    [Fact]
    public async Task APlannedBreakMustBeBookedForTomorrowOrLater()
    {
        var soon = _schedule.Local.AddHours(2);
        Assert.IsType<PlannedBreakResult.Invalid>(await Service().BookAsync(soon, soon.AddHours(2), null));

        var morning = NextMorning.After(_schedule.Local);
        Assert.IsType<PlannedBreakResult.Booked>(await Service().BookAsync(morning, morning.AddHours(24), "day off"));
        Assert.IsType<PlannedBreakResult.Invalid>(await Service().BookAsync(morning, morning.AddHours(25), null));
    }

    [Fact]
    public async Task APlannedBreakLiftsTheRulesAndIsNotCounted()
    {
        var start = NextMorning.After(_schedule.Local).AddHours(4);
        await Service().BookAsync(start, start.AddHours(3), "cinema");

        Pass(start - _schedule.Local);
        var status = await Service().GetAsync();

        Assert.Equal(BreakState.Active, status.State);
        Assert.True(status.Planned);
        Assert.Equal(0, status.TakenInLastSevenDays);
        Assert.Equal(0, status.NextWaitMinutes);

        Pass(TimeSpan.FromHours(3));
        Assert.False(await Service().IsBreakActiveAsync());
    }
}
