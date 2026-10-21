using FocusTool.Contracts.Insight;
using FocusTool.Enforcement;
using FocusTool.Time;
using Microsoft.Extensions.Hosting;

namespace FocusTool.Api.Enforcement;

/// <summary>Why the service is stopping, as Windows told it.</summary>
/// <remarks>
/// Set by the service lifetime, which is the only thing that hears the difference
/// between someone stopping the service and Windows shutting down.
/// </remarks>
public sealed class ServiceStopReason
{
    private volatile bool _requested;
    private volatile bool _shutdown;

    /// <summary>Someone asked for the service to stop: Services, sc.exe, or an uninstall.</summary>
    public bool Requested => _requested && !_shutdown;

    public void StopRequested() => _requested = true;

    public void SystemShuttingDown() => _shutdown = true;
}

/// <summary>
/// Records every way the service stopped that was not Windows shutting down.
/// </summary>
/// <remarks>
/// The light hardening of planning-brief-v3.md: one service, which Windows restarts
/// if it is killed, and which leaves a mark either way. There is no watchdog, so the
/// mark is the point. Stopping the service does not unblock anything on its own,
/// since the browser policy stays in the registry and the extension keeps its last
/// rules, but schedules stop moving, so it is a bypass worth seeing.
///
/// A kill cannot be recorded as it happens, so a marker file says the service is
/// running; finding it at the next start means the last run never stopped cleanly.
/// </remarks>
public sealed class ServiceRunRecorder : IHostedService
{
    private readonly string _markerPath;
    private readonly ServiceStopReason _reason;
    private readonly bool _enforcing;
    private readonly IInsightSink _insight;
    private readonly IScheduleClock _clock;

    /// <param name="enforcing">Whether this run enforces. A service that does not is recorded at start.</param>
    public ServiceRunRecorder(
        string markerPath,
        ServiceStopReason reason,
        bool enforcing,
        IInsightSink insight,
        IScheduleClock clock)
    {
        _markerPath = markerPath ?? throw new ArgumentNullException(nameof(markerPath));
        _reason = reason ?? throw new ArgumentNullException(nameof(reason));
        _enforcing = enforcing;
        _insight = insight ?? throw new ArgumentNullException(nameof(insight));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (File.Exists(_markerPath))
        {
            await RecordAsync(EnforcementInsightKinds.ServiceTerminatedUnexpectedly, cancellationToken).ConfigureAwait(false);
        }

        // An installed service that is not enforcing has had its configuration changed.
        if (!_enforcing)
        {
            await RecordAsync(EnforcementInsightKinds.EnforcementSwitchedOff, cancellationToken).ConfigureAwait(false);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(_markerPath)!);
        await File.WriteAllTextAsync(_markerPath, "running", cancellationToken).ConfigureAwait(false);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_reason.Requested)
        {
            await RecordAsync(EnforcementInsightKinds.ServiceStoppedOnRequest, cancellationToken).ConfigureAwait(false);
        }

        File.Delete(_markerPath);
    }

    private async Task RecordAsync(string kind, CancellationToken cancellationToken) =>
        await _insight.RecordAsync(
            new InsightEvent(
                Guid.NewGuid(),
                _clock.Now().Utc,
                EnforcementInsightKinds.Category,
                kind,
                new Dictionary<string, string>()),
            cancellationToken).ConfigureAwait(false);
}
