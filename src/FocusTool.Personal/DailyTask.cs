namespace FocusTool.Personal;

/// <summary>
/// Where a task got to.
/// </summary>
/// <remarks>
/// Named with a prefix because <c>TaskStatus</c> already exists in the base class
/// library and means something entirely different. The same reason the task type
/// itself is <see cref="DailyTask"/> rather than Task.
/// </remarks>
public enum DailyTaskStatus
{
    /// <summary>Planned for its day and not yet resolved.</summary>
    Planned = 0,

    Completed = 1,

    /// <summary>Moved to another day rather than finished or dropped.</summary>
    CarriedOver = 2,

    /// <summary>Deliberately dropped. Distinct from carried over on purpose.</summary>
    Abandoned = 3
}

/// <summary>
/// One thing planned for one day.
/// </summary>
/// <remarks>
/// Both halves of this matter to the scoreboard, not just completions. "Tasks
/// planned versus tasks completed" is one of the two questions the whole project
/// exists to answer, and a tool that only recorded finished work would make every
/// week look identical.
///
/// Carried over and abandoned are separate outcomes for the same reason. Moving
/// something to tomorrow and giving up on it are different behaviours, and
/// collapsing them would hide the more interesting one.
/// </remarks>
public sealed record DailyTask
{
    public DailyTask(
        Guid id,
        DateOnly date,
        string title,
        string? notes = null,
        DailyTaskStatus status = DailyTaskStatus.Planned,
        DateTimeOffset? completedAtUtc = null,
        DateTimeOffset? createdAtUtc = null,
        int? estimateMinutes = null,
        DateOnly? dueDate = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        if (estimateMinutes is <= 0 or > 24 * 60)
        {
            throw new ArgumentOutOfRangeException(nameof(estimateMinutes), estimateMinutes,
                "An estimate is between 1 minute and a day.");
        }

        if (status != DailyTaskStatus.Completed && completedAtUtc is not null)
        {
            throw new ArgumentException(
                $"A {status} task cannot carry a completion time.",
                nameof(completedAtUtc));
        }

        Id = id;
        Date = date;
        Title = title.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        Status = status;
        CompletedAtUtc = completedAtUtc;
        CreatedAtUtc = createdAtUtc;
        EstimateMinutes = estimateMinutes;
        DueDate = dueDate;
    }

    public Guid Id { get; }

    /// <summary>The local day this was planned for, in the effective timezone.</summary>
    public DateOnly Date { get; }

    public string Title { get; }

    public string? Notes { get; }

    public DailyTaskStatus Status { get; }

    /// <summary>
    /// Null unless completed, and null even then if trusted time was unavailable
    /// at the moment. Never borrowed from the system clock.
    /// </summary>
    public DateTimeOffset? CompletedAtUtc { get; }

    public DateTimeOffset? CreatedAtUtc { get; }

    /// <summary>How long it should take, for the day planner. Null when not estimated.</summary>
    public int? EstimateMinutes { get; }

    /// <summary>
    /// When it has to be done by, for the deadlines view. Separate from
    /// <see cref="Date"/>, which is the day it is planned for: an essay due Friday
    /// can be worked on Tuesday.
    /// </summary>
    public DateOnly? DueDate { get; }

    public bool IsResolved => Status != DailyTaskStatus.Planned;

    public DailyTask WithStatus(DailyTaskStatus status, DateTimeOffset? nowUtc) => new(
        Id,
        Date,
        Title,
        Notes,
        status,
        status == DailyTaskStatus.Completed ? nowUtc : null,
        CreatedAtUtc,
        EstimateMinutes,
        DueDate);
}
