using System.Collections.Immutable;
using FocusTool.Core.Breaks;

namespace FocusTool.Core.Storage;

/// <summary>
/// A wait measured on the machine's own timer, as stored. Ticks rather than a timer
/// type, so this project stays free of the time module, as with uninstall.
/// </summary>
public sealed record WaitTimerRecord(
    long ElapsedTicks,
    long LastMonotonicTicks,
    DateTimeOffset? LastTrustedUtc,
    long ElapsedTicksAtLastTrusted);

public enum BreakPhase
{
    /// <summary>Asked for; the wait is running.</summary>
    Waiting = 0,

    /// <summary>Running; rules are lifted until it ends.</summary>
    Active = 1
}

/// <summary>The unplanned break that is waiting or running.</summary>
/// <param name="WaitMinutes">The wait in minutes, or null when it waits until <paramref name="WaitUntilLocal"/>.</param>
/// <param name="ActiveSinceMonotonicTicks">
/// The monotonic reading when the break started. A later reading below it means the
/// machine restarted, which ends the break.
/// </param>
public sealed record CurrentBreakRecord(
    Guid Id,
    string Reason,
    int LengthMinutes,
    BreakPhase Phase,
    int? WaitMinutes,
    DateTime? WaitUntilLocal,
    WaitTimerRecord WaitTimer,
    long ActiveSinceMonotonicTicks);

/// <summary>A change to the settings, waiting for the next morning.</summary>
public sealed record PendingBreakSettingsRecord(
    BreakSettings Settings,
    DateTime EffectiveAtLocal,
    WaitTimerRecord Timer);

/// <summary>A break booked ahead. Local wall-clock times, like schedules.</summary>
public sealed record PlannedBreakRecord(Guid Id, DateTime StartLocal, DateTime EndLocal, string? Note);

/// <summary>Everything about breaks, stored as one document.</summary>
/// <param name="TakenUtc">When each unplanned break started, for the rolling seven-day count.</param>
public sealed record BreakRecord(
    BreakSettings Settings,
    PendingBreakSettingsRecord? PendingSettings,
    CurrentBreakRecord? Current,
    ImmutableArray<DateTimeOffset> TakenUtc,
    ImmutableArray<PlannedBreakRecord> Planned)
{
    public static BreakRecord Initial { get; } = new(BreakSettings.Default, null, null, [], []);
}

public interface IBreakStore
{
    /// <summary>The stored state, or null before anything was ever saved.</summary>
    Task<BreakRecord?> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(BreakRecord record, CancellationToken cancellationToken = default);
}
