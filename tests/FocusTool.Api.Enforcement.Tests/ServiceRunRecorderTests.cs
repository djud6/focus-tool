using FocusTool.Api.Enforcement;
using FocusTool.Enforcement;

namespace FocusTool.Api.Enforcement.Tests;

/// <summary>Every stop that is not Windows shutting down leaves a mark.</summary>
public class ServiceRunRecorderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "focus-tool-run-" + Guid.NewGuid().ToString("N"));
    private readonly RecordingSink _sink = new();

    private string Marker => Path.Combine(_directory, "service-running");

    private ServiceRunRecorder Recorder(ServiceStopReason reason, bool enforcing = true) =>
        new(Marker, reason, enforcing, _sink, new ManualScheduleClock());

    private string[] Kinds => _sink.Events.Select(e => e.Kind).ToArray();

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public async Task ACleanRunAndShutdownRecordNothing()
    {
        var reason = new ServiceStopReason();
        var recorder = Recorder(reason);

        await recorder.StartAsync(default);
        reason.StopRequested();
        reason.SystemShuttingDown();
        await recorder.StopAsync(default);

        Assert.Empty(Kinds);
        Assert.False(File.Exists(Marker));
    }

    [Fact]
    public async Task StoppingTheServiceIsRecorded()
    {
        var reason = new ServiceStopReason();
        var recorder = Recorder(reason);

        await recorder.StartAsync(default);
        reason.StopRequested();
        await recorder.StopAsync(default);

        Assert.Equal([EnforcementInsightKinds.ServiceStoppedOnRequest], Kinds);
    }

    [Fact]
    public async Task AKillIsRecordedAtTheNextStart()
    {
        // Started, then never stopped: the process was killed.
        await Recorder(new ServiceStopReason()).StartAsync(default);

        await Recorder(new ServiceStopReason()).StartAsync(default);

        Assert.Equal([EnforcementInsightKinds.ServiceTerminatedUnexpectedly], Kinds);
    }

    [Fact]
    public async Task AServiceThatDoesNotEnforceIsRecorded()
    {
        await Recorder(new ServiceStopReason(), enforcing: false).StartAsync(default);

        Assert.Equal([EnforcementInsightKinds.EnforcementSwitchedOff], Kinds);
    }
}
