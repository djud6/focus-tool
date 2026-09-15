namespace FocusTool.Personal;

/// <summary>
/// The canonical event names the tasks, pomodoro and calendar modules write to
/// the Insight Log.
/// </summary>
/// <remarks>
/// Separate from the enforcement list by design. Neither side can see the
/// other's vocabulary, and neither needs to.
/// </remarks>
public static class PersonalInsightKinds
{
    public const string TasksCategory = "tasks";
    public const string PomodoroCategory = "pomodoro";
    public const string CalendarCategory = "calendar";

    // Tasks. The planned-versus-completed pair is half of what the scoreboard
    // exists to answer, so both sides of it have to be recorded, not just
    // completions.
    public const string TaskPlanned = "TaskPlanned";
    public const string TaskCompleted = "TaskCompleted";
    public const string TaskCarriedOver = "TaskCarriedOver";
    public const string TaskAbandoned = "TaskAbandoned";

    // Pomodoro. Logged for tracking only. Nothing here may affect the blocker.
    public const string SessionStarted = "SessionStarted";
    public const string SessionCompleted = "SessionCompleted";
    public const string SessionAbandoned = "SessionAbandoned";
    public const string BreakStarted = "BreakStarted";

    public const string EventCreated = "EventCreated";
}
