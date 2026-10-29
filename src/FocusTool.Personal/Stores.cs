namespace FocusTool.Personal;

/// <summary>
/// Where tasks, sessions and events live.
/// </summary>
/// <remarks>
/// A separate database from the blocker's, not merely separate tables. Task data
/// changes constantly and enforcement state almost never, and a corrupt write on
/// the busy side must not be able to take down the side that has to survive a
/// reboot. It also keeps the file permissions honest: this one is ordinary user
/// data and does not need the protection the enforcement state does.
/// </remarks>
public interface ITaskStore
{
    Task<IReadOnlyList<DailyTask>> ForDateAsync(DateOnly date, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DailyTask>> ForRangeAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    Task<DailyTask?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task SaveAsync(DailyTask task, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface IPomodoroStore
{
    Task<IReadOnlyList<PomodoroSession>> ForRangeAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken cancellationToken = default);

    Task<PomodoroSession?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task SaveAsync(PomodoroSession session, CancellationToken cancellationToken = default);
}

public interface ICalendarStore
{
    Task<IReadOnlyList<CalendarEvent>> ForRangeAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken cancellationToken = default);

    Task<CalendarEvent?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task SaveAsync(CalendarEvent calendarEvent, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>
/// The clock, as this side of the product sees it.
/// </summary>
/// <remarks>
/// Declared here rather than reusing the enforcement one, because this assembly
/// cannot reference anything on that side and must not learn how to. The
/// composition root supplies an adapter over the same underlying trusted clock.
///
/// The service's adapter falls back to the machine clock when trusted time is not
/// available. Nothing personal gates a restriction, and a null start made a pomodoro
/// finish the moment it began. Callers still handle null.
/// </remarks>
public interface IPersonalClock
{
    DateTimeOffset? TryGetNowUtc();
}

/// <summary>Told when a work session starts, so the focus list can be blocked.</summary>
/// <remarks>
/// Implemented in the composition root, the one place that sees both sides, so this
/// assembly still names nothing on the enforcement side. A work session can only ever
/// add blocks through it; there is nothing here that can lift one.
/// </remarks>
public interface IWorkSessionListener
{
    void WorkStarted(int plannedMinutes);
}
