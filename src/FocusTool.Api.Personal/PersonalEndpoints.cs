using System.Globalization;
using FocusTool.Contracts.Insight;
using FocusTool.Personal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FocusTool.Api.Personal;

// Wire shapes, matching contracts/openapi.yaml. "Task" on the wire, DailyTask in
// the domain, because Task already means something else in C#.
public sealed record ApiTask(
    Guid Id,
    DateOnly Date,
    string Title,
    string? Notes,
    string Status,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? CreatedAtUtc,
    int? EstimateMinutes,
    DateOnly? DueDate);

public sealed record ApiTaskInput(
    DateOnly Date,
    string Title,
    string? Notes,
    int? EstimateMinutes = null,
    DateOnly? DueDate = null);

/// <param name="EstimateMinutes">A new estimate; 0 clears it. Null leaves it as it is.</param>
/// <param name="DueDate">
/// A string rather than a date so that clearing can be told apart from leaving alone:
/// absent or null keeps it, "" clears it, and "yyyy-MM-dd" sets it.
/// </param>
public sealed record ApiTaskPatch(
    string? Title,
    string? Notes,
    string? Status,
    int? EstimateMinutes = null,
    string? DueDate = null);

public sealed record ApiPomodoroSession(
    Guid Id,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? EndedAtUtc,
    int PlannedMinutes,
    string Phase,
    string Outcome,
    Guid? TaskId);

public sealed record ApiPomodoroSessionInput(int PlannedMinutes, string Phase, Guid? TaskId);

public sealed record ApiSessionPatch(string Outcome);

public sealed record ApiCalendarEvent(
    Guid Id,
    string Title,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    bool AllDay,
    string? Notes);

public sealed record ApiCalendarEventInput(
    string Title,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    bool AllDay,
    string? Notes);

public static class PersonalEndpoints
{
    /// <summary>
    /// Maps tasks, pomodoro and calendar.
    /// </summary>
    /// <remarks>
    /// Note what is not here: nothing that touches a rule, a restriction or a
    /// countdown. This assembly cannot even name those types, because the
    /// banned-symbol list turns an attempt into a build failure. Completing a
    /// pomodoro session cannot unlock anything, and there is no route through
    /// which it could.
    /// </remarks>
    public static IEndpointRouteBuilder MapPersonalEndpoints(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api");

        api.MapGet("/tasks", GetTasks);
        api.MapPost("/tasks", CreateTask);
        api.MapPatch("/tasks/{taskId:guid}", PatchTask);
        api.MapDelete("/tasks/{taskId:guid}", DeleteTask);

        api.MapGet("/pomodoro/sessions", GetSessions);
        api.MapPost("/pomodoro/sessions", StartSession);
        api.MapPatch("/pomodoro/sessions/{sessionId:guid}", FinishSession);

        api.MapGet("/calendar/events", GetEvents);
        api.MapPost("/calendar/events", CreateEvent);
        api.MapDelete("/calendar/events/{eventId:guid}", DeleteEvent);

        return routes;
    }

    private static async Task<IResult> GetTasks(DateOnly date, ITaskStore store, CancellationToken cancellationToken)
    {
        var tasks = await store.ForDateAsync(date, cancellationToken);

        return Results.Ok(tasks.Select(ToApi).ToArray());
    }

    private static async Task<IResult> CreateTask(
        ApiTaskInput input,
        ITaskStore store,
        IPersonalClock clock,
        IInsightSink insight,
        CancellationToken cancellationToken)
    {
        DailyTask task;
        try
        {
            task = new DailyTask(Guid.NewGuid(), input.Date, input.Title, input.Notes,
                createdAtUtc: clock.TryGetNowUtc(), estimateMinutes: input.EstimateMinutes, dueDate: input.DueDate);
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(new { title = "The task is not valid.", detail = ex.Message });
        }

        await store.SaveAsync(task, cancellationToken);

        // Planned is recorded as well as completed. A tool that only logged
        // finished work would make every week look the same, and "planned versus
        // completed" is half of what the scoreboard exists to answer.
        await Record(insight, clock, PersonalInsightKinds.TasksCategory, PersonalInsightKinds.TaskPlanned,
            cancellationToken, ("taskId", task.Id.ToString("N")));

        return Results.Created($"/api/tasks/{task.Id}", ToApi(task));
    }

    private static async Task<IResult> PatchTask(
        Guid taskId,
        ApiTaskPatch patch,
        ITaskStore store,
        IPersonalClock clock,
        IInsightSink insight,
        CancellationToken cancellationToken)
    {
        var existing = await store.GetAsync(taskId, cancellationToken);
        if (existing is null) return Results.NotFound();

        var updated = existing;

        if (!TryPatchDueDate(patch.DueDate, existing.DueDate, out var dueDate))
        {
            return Results.BadRequest(new
            {
                title = "The task is not valid.",
                detail = "A due date is yyyy-MM-dd, or \"\" to clear it."
            });
        }

        if (patch.Title is not null || patch.Notes is not null || patch.EstimateMinutes is not null
            || dueDate != existing.DueDate)
        {
            try
            {
                updated = new DailyTask(
                    existing.Id,
                    existing.Date,
                    patch.Title ?? existing.Title,
                    patch.Notes ?? existing.Notes,
                    existing.Status,
                    existing.CompletedAtUtc,
                    existing.CreatedAtUtc,
                    patch.EstimateMinutes switch { null => existing.EstimateMinutes, 0 => null, var m => m },
                    dueDate);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { title = "The task is not valid.", detail = ex.Message });
            }
        }

        if (patch.Status is not null)
        {
            if (!Enum.TryParse<DailyTaskStatus>(patch.Status, ignoreCase: true, out var status))
            {
                return Results.BadRequest(new
                {
                    title = "Unknown task status.",
                    detail = $"Expected one of: {string.Join(", ", Enum.GetNames<DailyTaskStatus>())}."
                });
            }

            var changed = status != existing.Status;
            updated = updated.WithStatus(status, clock.TryGetNowUtc());

            if (changed)
            {
                await Record(insight, clock, PersonalInsightKinds.TasksCategory, KindFor(status),
                    cancellationToken, ("taskId", taskId.ToString("N")));
            }
        }

        await store.SaveAsync(updated, cancellationToken);

        return Results.Ok(ToApi(updated));
    }

    private static async Task<IResult> DeleteTask(Guid taskId, ITaskStore store, CancellationToken cancellationToken) =>
        await store.DeleteAsync(taskId, cancellationToken) ? Results.NoContent() : Results.NotFound();

    private static async Task<IResult> GetSessions(
        DateOnly from,
        DateOnly to,
        IPomodoroStore store,
        CancellationToken cancellationToken)
    {
        var sessions = await store.ForRangeAsync(
            new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            new DateTimeOffset(to.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero),
            cancellationToken);

        return Results.Ok(sessions.Select(ToApi).ToArray());
    }

    private static async Task<IResult> StartSession(
        ApiPomodoroSessionInput input,
        IPomodoroStore store,
        IPersonalClock clock,
        IInsightSink insight,
        IEnumerable<IWorkSessionListener> listeners,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<SessionPhase>(input.Phase, ignoreCase: true, out var phase))
        {
            return Results.BadRequest(new { title = "Unknown session phase.", detail = "Expected work or break." });
        }

        PomodoroSession session;
        try
        {
            session = new PomodoroSession(
                Guid.NewGuid(), clock.TryGetNowUtc(), input.PlannedMinutes, phase, taskId: input.TaskId);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return Results.BadRequest(new { title = "The session is not valid.", detail = ex.Message });
        }

        await store.SaveAsync(session, cancellationToken);

        if (phase == SessionPhase.Work)
        {
            foreach (var listener in listeners) listener.WorkStarted(session.PlannedMinutes);
        }

        await Record(insight, clock, PersonalInsightKinds.PomodoroCategory,
            phase == SessionPhase.Work ? PersonalInsightKinds.SessionStarted : PersonalInsightKinds.BreakStarted,
            cancellationToken, ("sessionId", session.Id.ToString("N")));

        return Results.Created($"/api/pomodoro/sessions/{session.Id}", ToApi(session));
    }

    private static async Task<IResult> FinishSession(
        Guid sessionId,
        ApiSessionPatch patch,
        IPomodoroStore store,
        IPersonalClock clock,
        IInsightSink insight,
        CancellationToken cancellationToken)
    {
        var existing = await store.GetAsync(sessionId, cancellationToken);
        if (existing is null) return Results.NotFound();

        if (!Enum.TryParse<SessionOutcome>(patch.Outcome, ignoreCase: true, out var outcome)
            || outcome == SessionOutcome.Running)
        {
            return Results.BadRequest(new
            {
                title = "Unknown session outcome.",
                detail = "Expected completed or abandoned."
            });
        }

        var finished = existing.Finish(outcome, clock.TryGetNowUtc());

        await store.SaveAsync(finished, cancellationToken);

        await Record(insight, clock, PersonalInsightKinds.PomodoroCategory,
            outcome == SessionOutcome.Completed
                ? PersonalInsightKinds.SessionCompleted
                : PersonalInsightKinds.SessionAbandoned,
            cancellationToken,
            ("sessionId", sessionId.ToString("N")),
            ("plannedMinutes", finished.PlannedMinutes.ToString()));

        return Results.Ok(ToApi(finished));
    }

    private static async Task<IResult> GetEvents(
        DateOnly from,
        DateOnly to,
        ICalendarStore store,
        CancellationToken cancellationToken)
    {
        var events = await store.ForRangeAsync(
            new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            new DateTimeOffset(to.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero),
            cancellationToken);

        return Results.Ok(events.Select(ToApi).ToArray());
    }

    private static async Task<IResult> CreateEvent(
        ApiCalendarEventInput input,
        ICalendarStore store,
        IPersonalClock clock,
        IInsightSink insight,
        CancellationToken cancellationToken)
    {
        CalendarEvent calendarEvent;
        try
        {
            calendarEvent = new CalendarEvent(
                Guid.NewGuid(), input.Title, input.StartsAt, input.EndsAt, input.AllDay, input.Notes);
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(new { title = "The event is not valid.", detail = ex.Message });
        }

        await store.SaveAsync(calendarEvent, cancellationToken);

        await Record(insight, clock, PersonalInsightKinds.CalendarCategory, PersonalInsightKinds.EventCreated,
            cancellationToken, ("eventId", calendarEvent.Id.ToString("N")));

        return Results.Created($"/api/calendar/events/{calendarEvent.Id}", ToApi(calendarEvent));
    }

    private static async Task<IResult> DeleteEvent(
        Guid eventId,
        ICalendarStore store,
        CancellationToken cancellationToken) =>
        await store.DeleteAsync(eventId, cancellationToken) ? Results.NoContent() : Results.NotFound();

    private static string KindFor(DailyTaskStatus status) => status switch
    {
        DailyTaskStatus.Completed => PersonalInsightKinds.TaskCompleted,
        DailyTaskStatus.CarriedOver => PersonalInsightKinds.TaskCarriedOver,
        DailyTaskStatus.Abandoned => PersonalInsightKinds.TaskAbandoned,
        _ => PersonalInsightKinds.TaskPlanned
    };

    /// <summary>
    /// Records an event, skipping it entirely when time is not trusted.
    /// </summary>
    /// <remarks>
    /// The scoreboard is evidence, and an entry timestamped by a clock the user
    /// controls is not evidence. Dropping the event is the honest option: a gap in
    /// the record is visible, whereas a plausible-looking wrong timestamp is not.
    /// </remarks>
    private static async ValueTask Record(
        IInsightSink insight,
        IPersonalClock clock,
        string category,
        string kind,
        CancellationToken cancellationToken,
        params (string Key, string Value)[] tags)
    {
        if (clock.TryGetNowUtc() is not { } now) return;

        await insight.RecordAsync(
            new InsightEvent(
                Guid.NewGuid(),
                now,
                category,
                kind,
                tags.ToDictionary(t => t.Key, t => t.Value)),
            cancellationToken);
    }

    /// <summary>Absent keeps the due date, "" clears it, a date sets it. Anything else is refused.</summary>
    internal static bool TryPatchDueDate(string? patch, DateOnly? existing, out DateOnly? dueDate)
    {
        dueDate = existing;
        if (patch is null) return true;

        if (patch.Length == 0)
        {
            dueDate = null;
            return true;
        }

        if (!DateOnly.TryParseExact(patch, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        dueDate = parsed;
        return true;
    }

    private static ApiTask ToApi(DailyTask task) => new(
        task.Id,
        task.Date,
        task.Title,
        task.Notes,
        char.ToLowerInvariant(task.Status.ToString()[0]) + task.Status.ToString()[1..],
        task.CompletedAtUtc,
        task.CreatedAtUtc,
        task.EstimateMinutes,
        task.DueDate);

    private static ApiPomodoroSession ToApi(PomodoroSession session) => new(
        session.Id,
        session.StartedAtUtc,
        session.EndedAtUtc,
        session.PlannedMinutes,
        session.Phase.ToString().ToLowerInvariant(),
        session.Outcome.ToString().ToLowerInvariant(),
        session.TaskId);

    private static ApiCalendarEvent ToApi(CalendarEvent calendarEvent) => new(
        calendarEvent.Id,
        calendarEvent.Title,
        calendarEvent.StartsAt,
        calendarEvent.EndsAt,
        calendarEvent.AllDay,
        calendarEvent.Notes);
}
