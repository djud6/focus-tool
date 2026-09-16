namespace FocusTool.Personal;

public enum SessionPhase
{
    Work = 0,
    Break = 1
}

public enum SessionOutcome
{
    Running = 0,
    Completed = 1,
    Abandoned = 2
}

/// <summary>
/// One work or break interval, logged.
/// </summary>
/// <remarks>
/// <b>This type has no effect on the blocker, and cannot acquire one.</b>
///
/// That is enforced rather than intended: this assembly is forbidden by a
/// banned-symbol list from referencing any rules or enforcement namespace, and the
/// build fails if that changes. The reason is not tidiness. Once a session could
/// touch a restriction, "finish a session, unlock ten minutes of YouTube" becomes
/// a small change on a bad evening, and that feature was considered and rejected:
/// pairing focused work with the highest-stimulation reward available is the worst
/// possible design, because it trains work as the price paid for the reward and
/// puts the contrast exactly where the next block has to start.
///
/// <see cref="TaskId"/> is a loose reference for tracking only. It does not change
/// the task, and nothing checks that it still exists.
/// </remarks>
public sealed record PomodoroSession
{
    public PomodoroSession(
        Guid id,
        DateTimeOffset? startedAtUtc,
        int plannedMinutes,
        SessionPhase phase,
        SessionOutcome outcome = SessionOutcome.Running,
        DateTimeOffset? endedAtUtc = null,
        Guid? taskId = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(plannedMinutes, 0);

        if (outcome == SessionOutcome.Running && endedAtUtc is not null)
        {
            throw new ArgumentException("A running session has not ended.", nameof(endedAtUtc));
        }

        if (startedAtUtc is not null && endedAtUtc is not null && endedAtUtc < startedAtUtc)
        {
            throw new ArgumentException("A session cannot end before it started.", nameof(endedAtUtc));
        }

        Id = id;
        StartedAtUtc = startedAtUtc;
        PlannedMinutes = plannedMinutes;
        Phase = phase;
        Outcome = outcome;
        EndedAtUtc = endedAtUtc;
        TaskId = taskId;
    }

    public Guid Id { get; }

    /// <summary>Null when trusted time was unavailable at the start.</summary>
    public DateTimeOffset? StartedAtUtc { get; }

    public DateTimeOffset? EndedAtUtc { get; }

    public int PlannedMinutes { get; }

    public SessionPhase Phase { get; }

    public SessionOutcome Outcome { get; }

    /// <summary>Optional, for tracking only. Has no effect on the task.</summary>
    public Guid? TaskId { get; }

    public bool IsRunning => Outcome == SessionOutcome.Running;

    public PomodoroSession Finish(SessionOutcome outcome, DateTimeOffset? nowUtc)
    {
        if (outcome == SessionOutcome.Running)
        {
            throw new ArgumentException("Finishing a session requires a terminal outcome.", nameof(outcome));
        }

        return new PomodoroSession(Id, StartedAtUtc, PlannedMinutes, Phase, outcome, nowUtc, TaskId);
    }
}

/// <summary>An entry in the local calendar. No external sync, by decision.</summary>
public sealed record CalendarEvent
{
    public CalendarEvent(
        Guid id,
        string title,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        bool allDay = false,
        string? notes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        if (endsAt < startsAt)
        {
            throw new ArgumentException("An event cannot end before it starts.", nameof(endsAt));
        }

        Id = id;
        Title = title.Trim();
        StartsAt = startsAt;
        EndsAt = endsAt;
        AllDay = allDay;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    public Guid Id { get; }

    public string Title { get; }

    public DateTimeOffset StartsAt { get; }

    public DateTimeOffset EndsAt { get; }

    public bool AllDay { get; }

    public string? Notes { get; }

    public TimeSpan Duration => EndsAt - StartsAt;
}
