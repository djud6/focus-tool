using FocusTool.Api.Enforcement;
using FocusTool.Enforcement;
using FocusTool.Enforcement.Storage;
using FocusTool.Time;
using Microsoft.Data.Sqlite;

namespace FocusTool.Api.Enforcement.Tests;

internal sealed class ManualMonotonicClock : IMonotonicClock
{
    public long Ticks { get; set; } = TimeSpan.FromHours(1).Ticks;

    public void Advance(TimeSpan by) => Ticks += by.Ticks;

    /// <summary>The counter restarts at boot, having been up for the given time since.</summary>
    public void RebootAndRunFor(TimeSpan uptime) => Ticks = uptime.Ticks;
}

/// <summary>
/// The uninstall wait, against a real SQLite store, so restarts of the service are
/// exercised by building a second service over the same database.
/// </summary>
public class UninstallServiceTests : IAsyncLifetime
{
    private string _directory = string.Empty;
    private EnforcementDatabase _database = null!;
    private readonly ManualMonotonicClock _monotonic = new();
    private readonly StubClock _trusted = new() { Now = null };
    private readonly RecordingSink _sink = new();

    public async Task InitializeAsync()
    {
        _directory = Path.Combine(Path.GetTempPath(), "focus-tool-uninstall-" + Guid.NewGuid().ToString("N"));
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

    private UninstallService NewService() =>
        new(new SqliteUninstallStore(_database), _monotonic, _trusted, _sink);

    [Fact]
    public async Task NothingIsPendingOnAFreshInstall()
    {
        var status = await NewService().AdvanceAsync();

        Assert.Equal(UninstallState.None, status.State);
    }

    [Fact]
    public async Task TheWaitIsFiveDays()
    {
        var status = await NewService().RequestAsync();

        Assert.Equal(UninstallState.Waiting, status.State);
        Assert.Equal(TimeSpan.FromDays(5), status.Required);
        Assert.Equal(TimeSpan.Zero, status.Elapsed);
    }

    [Fact]
    public async Task FiveDaysOfflineServesTheWait()
    {
        var service = NewService();
        await service.RequestAsync();

        _monotonic.Advance(TimeSpan.FromDays(5) - TimeSpan.FromMinutes(1));
        Assert.Equal(UninstallState.Waiting, (await service.AdvanceAsync()).State);

        _monotonic.Advance(TimeSpan.FromMinutes(1));
        var status = await service.AdvanceAsync();

        Assert.Equal(UninstallState.Ready, status.State);
        Assert.False(status.TimeConfirmedOnline);
    }

    [Fact]
    public async Task RequestingAgainDoesNotRestartTheWait()
    {
        var service = NewService();
        await service.RequestAsync();
        _monotonic.Advance(TimeSpan.FromDays(2));

        var again = await service.RequestAsync();

        Assert.Equal(TimeSpan.FromDays(2), again.Elapsed);
    }

    [Fact]
    public async Task TheWaitSurvivesTheServiceRestarting()
    {
        await NewService().RequestAsync();
        _monotonic.Advance(TimeSpan.FromDays(3));

        // A new service over the same database, as after a crash or an update.
        var status = await NewService().AdvanceAsync();

        Assert.Equal(TimeSpan.FromDays(3), status.Elapsed);
    }

    [Fact]
    public async Task ARebootOfflineCountsOnlyTheTimeSinceBoot()
    {
        var service = NewService();
        await service.RequestAsync();
        _monotonic.Advance(TimeSpan.FromDays(1));
        await service.AdvanceAsync();

        _monotonic.RebootAndRunFor(TimeSpan.FromHours(3));
        var status = await NewService().AdvanceAsync();

        Assert.Equal(TimeSpan.FromDays(1) + TimeSpan.FromHours(3), status.Elapsed);
    }

    [Fact]
    public async Task ShutDownTimeIsCreditedOnceOnline()
    {
        var start = new DateTimeOffset(2026, 9, 17, 9, 0, 0, TimeSpan.Zero);
        _trusted.Now = start;

        var service = NewService();
        await service.RequestAsync();
        _monotonic.Advance(TimeSpan.FromHours(8));
        _trusted.Now = start.AddHours(8);
        await service.AdvanceAsync();

        // Off for 12 hours, then up for 1 hour and online.
        _monotonic.RebootAndRunFor(TimeSpan.FromHours(1));
        _trusted.Now = start.AddHours(8 + 12 + 1);
        var status = await NewService().AdvanceAsync();

        Assert.Equal(TimeSpan.FromHours(21), status.Elapsed);
        Assert.True(status.TimeConfirmedOnline);
    }

    [Fact]
    public async Task CancellingClearsTheRequest()
    {
        var service = NewService();
        await service.RequestAsync();
        _monotonic.Advance(TimeSpan.FromDays(4));

        await service.AbandonAsync();

        Assert.Equal(UninstallState.None, (await service.AdvanceAsync()).State);

        // And a new request starts from zero rather than inheriting the four days.
        Assert.Equal(TimeSpan.Zero, (await service.RequestAsync()).Elapsed);
    }

    [Fact]
    public async Task AServedUninstallLapsesAfterADay()
    {
        var service = NewService();
        await service.RequestAsync();
        _monotonic.Advance(TimeSpan.FromDays(5));

        var ready = await service.AdvanceAsync();
        Assert.Equal(UninstallState.Ready, ready.State);
        Assert.Equal(TimeSpan.FromHours(24), ready.ReadyWindowRemaining);

        _monotonic.Advance(TimeSpan.FromHours(24));

        Assert.Equal(UninstallState.None, (await service.AdvanceAsync()).State);
    }

    [Fact]
    public async Task TheLifecycleIsRecordedWhenTimeIsTrusted()
    {
        _trusted.Now = new DateTimeOffset(2026, 9, 17, 9, 0, 0, TimeSpan.Zero);
        var service = NewService();

        await service.RequestAsync();
        _monotonic.Advance(TimeSpan.FromDays(5));
        _trusted.Now = _trusted.Now.Value.AddDays(5);
        await service.AdvanceAsync();
        await service.AbandonAsync();

        Assert.Equal(
            [
                EnforcementInsightKinds.UninstallRequested,
                EnforcementInsightKinds.UninstallWaitServed,
                EnforcementInsightKinds.UninstallAbandoned
            ],
            _sink.Events.Select(e => e.Kind).ToArray());
    }
}
