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
/// It returns null when time is not trusted, and callers store null rather than
/// substituting the system clock. A task that says it was completed at an unknown
/// time is honest; one that borrows a number the user could have set is not.
/// </remarks>
public interface IPersonalClock
{
    DateTimeOffset? TryGetNowUtc();
}
