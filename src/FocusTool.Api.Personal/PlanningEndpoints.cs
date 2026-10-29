using System.Globalization;
using FocusTool.Personal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FocusTool.Api.Personal;

// Wire shapes, matching contracts/openapi.yaml. Times of day are "HH:mm" strings and
// days are lowercase names, the same as rule windows.
public sealed record ApiIntakeInput(string Text);

public sealed record ApiTaskDraft(string Title, int? EstimateMinutes, string? Notes);

public sealed record ApiEventDraft(string Title, string Day, string Start, string End, string? Notes);

public sealed record ApiIntakeResult(string Source, ApiTaskDraft[] Tasks, ApiEventDraft[] Events);

public sealed record ApiRecurringEventInput(string Title, string Day, string Start, string End, string? Notes);

public sealed record ApiRecurringEvent(Guid Id, string Title, string Day, string Start, string End, string? Notes);

public sealed record ApiPlanBlock(string Start, string End, string Kind, string Title, Guid? TaskId);

public sealed record ApiPlanSettings(
    int? FocusMinutes,
    int? ShortBreakMinutes,
    int? LongBreakMinutes,
    int? LongBreakEvery,
    string? DayStart,
    string? DayEnd,
    string? LunchStart,
    int? LunchMinutes);

public sealed record ApiPlanDraftInput(DateOnly Date, ApiPlanSettings? Settings);

public sealed record ApiUnplaced(Guid TaskId, string Title, int Minutes);

public sealed record ApiPlanDraft(ApiPlanBlock[] Blocks, ApiUnplaced[] Unplaced);

public static class PlanningEndpoints
{
    /// <summary>
    /// Maps intake, recurring events and the day plan.
    /// </summary>
    /// <remarks>
    /// Intake and the draft plan save nothing: they return drafts for the person to
    /// review. Saving goes through the ordinary task routes and the plan PUT, so what
    /// gets stored is always what someone looked at.
    /// </remarks>
    public static IEndpointRouteBuilder MapPlanningEndpoints(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api");

        api.MapPost("/intake", Intake);

        api.MapGet("/calendar/recurring", GetRecurring);
        api.MapPost("/calendar/recurring", CreateRecurring);
        api.MapDelete("/calendar/recurring/{eventId:guid}", DeleteRecurring);

        api.MapPost("/plan/draft", Draft);
        api.MapGet("/plan", GetPlan);
        api.MapPut("/plan", SavePlan);

        return routes;
    }

    /// <summary>The first registered extractor that can read the request does.</summary>
    private static async Task<IResult> Intake(
        ApiIntakeInput input,
        IEnumerable<ITaskExtractor> extractors,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.Text)) return Problem("Write at least one thing to do.");
        if (input.Text.Length > 20_000) return Problem("That is more than 20,000 characters. Split it up.");

        var request = new IntakeRequest(input.Text, []);
        if (extractors.FirstOrDefault(e => e.CanRead(request)) is not { } extractor)
        {
            return Problem("Nothing here can read that.");
        }

        var result = await extractor.ExtractAsync(request, cancellationToken);

        return Results.Ok(new ApiIntakeResult(
            result.Source,
            [.. result.Tasks.Select(t => new ApiTaskDraft(t.Title, t.EstimateMinutes, t.Notes))],
            [.. result.Events.Select(e => new ApiEventDraft(e.Title, DayName(e.Day), Time(e.Start), Time(e.End), e.Notes))]));
    }

    private static async Task<IResult> GetRecurring(IRecurringEventStore store, CancellationToken cancellationToken) =>
        Results.Ok((await store.AllAsync(cancellationToken)).Select(ToApi).ToArray());

    private static async Task<IResult> CreateRecurring(
        ApiRecurringEventInput input,
        IRecurringEventStore store,
        CancellationToken cancellationToken)
    {
        if (!TryDay(input.Day, out var day) || !TryTime(input.Start, out var start) || !TryTime(input.End, out var end))
        {
            return Problem("Give a day and a start and end time (HH:mm).");
        }

        RecurringEvent recurring;
        try
        {
            recurring = new RecurringEvent(Guid.NewGuid(), input.Title, day, start, end, input.Notes);
        }
        catch (ArgumentException ex)
        {
            return Problem(ex.Message);
        }

        await store.SaveAsync(recurring, cancellationToken);

        return Results.Created($"/api/calendar/recurring/{recurring.Id}", ToApi(recurring));
    }

    private static async Task<IResult> DeleteRecurring(Guid eventId, IRecurringEventStore store, CancellationToken cancellationToken) =>
        await store.DeleteAsync(eventId, cancellationToken) ? Results.NoContent() : Results.NotFound();

    private static async Task<IResult> Draft(
        ApiPlanDraftInput input,
        ITaskStore tasks,
        ICalendarStore calendar,
        IRecurringEventStore recurring,
        IPersonalClock clock,
        CancellationToken cancellationToken)
    {
        if (ToSettings(input.Settings, out var problem) is not { } settings) return Problem(problem!);

        var now = (clock.TryGetNowUtc() ?? DateTimeOffset.UnixEpoch).ToLocalTime();
        var today = DateOnly.FromDateTime(now.DateTime);
        if (input.Date < today) return Problem("That day has already gone.");

        // Today starts from now, rounded up to the next five minutes.
        var from = TimeOnly.MinValue;
        if (input.Date == today)
        {
            var minutes = (int)Math.Ceiling(now.TimeOfDay.TotalMinutes / 5) * 5;
            if (minutes >= 24 * 60) return Results.Ok(new ApiPlanDraft([], []));
            from = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minutes));
        }

        var open = (await tasks.ForDateAsync(input.Date, cancellationToken))
            .Where(t => t.Status == DailyTaskStatus.Planned)
            .Select(t => new PlannerTask(t.Id, t.Title, t.EstimateMinutes ?? settings.FocusMinutes))
            .ToList();

        var fixedBlocks = await FixedBlocksAsync(input.Date, calendar, recurring, cancellationToken);
        var result = DayPlanner.Plan(settings, from, fixedBlocks, open);

        return Results.Ok(new ApiPlanDraft(
            [.. result.Blocks.Select(ToApi)],
            [.. result.Unplaced.Select(u => new ApiUnplaced(u.TaskId, u.Title, u.Minutes))]));
    }

    private static async Task<IResult> GetPlan(DateOnly date, IPlanStore store, CancellationToken cancellationToken) =>
        Results.Ok((await store.ForDateAsync(date, cancellationToken)).Select(ToApi).ToArray());

    private static async Task<IResult> SavePlan(
        DateOnly date,
        ApiPlanBlock[] blocks,
        IPlanStore store,
        CancellationToken cancellationToken)
    {
        if (blocks.Length > 200) return Problem("A day holds at most 200 blocks.");

        var parsed = new List<PlanBlock>();
        foreach (var block in blocks)
        {
            if (!TryTime(block.Start, out var start) || !TryTime(block.End, out var end) || end <= start
                || !Enum.TryParse<PlanBlockKind>(block.Kind, ignoreCase: true, out var kind)
                || string.IsNullOrWhiteSpace(block.Title))
            {
                return Problem($"The block \"{block.Title}\" needs a kind, a title and a start before its end.");
            }

            parsed.Add(new PlanBlock(start, end, kind, block.Title.Trim(), block.TaskId));
        }

        parsed.Sort((a, b) => a.Start.CompareTo(b.Start));
        await store.SaveAsync(date, parsed, cancellationToken);

        return Results.Ok(parsed.Select(ToApi).ToArray());
    }

    /// <summary>Calendar events and recurring events on that day, as the blocks the planner works around.</summary>
    private static async Task<List<PlanBlock>> FixedBlocksAsync(
        DateOnly date,
        ICalendarStore calendar,
        IRecurringEventStore recurring,
        CancellationToken cancellationToken)
    {
        var dayStart = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeZoneInfo.Local.GetUtcOffset(date.ToDateTime(TimeOnly.MinValue)));
        var dayEnd = dayStart.AddDays(1);

        var blocks = new List<PlanBlock>();

        foreach (var e in await calendar.ForRangeAsync(dayStart, dayEnd, cancellationToken))
        {
            if (e.AllDay) continue;

            var start = e.StartsAt.ToLocalTime() < dayStart ? TimeOnly.MinValue : TimeOnly.FromDateTime(e.StartsAt.ToLocalTime().DateTime);
            var end = e.EndsAt.ToLocalTime() >= dayEnd ? TimeOnly.MaxValue : TimeOnly.FromDateTime(e.EndsAt.ToLocalTime().DateTime);
            if (end > start) blocks.Add(new PlanBlock(start, end, PlanBlockKind.Event, e.Title));
        }

        blocks.AddRange((await recurring.AllAsync(cancellationToken))
            .Where(r => r.Day == date.DayOfWeek)
            .Select(r => new PlanBlock(r.Start, r.End, PlanBlockKind.Event, r.Title)));

        return blocks;
    }

    private static PlanSettings? ToSettings(ApiPlanSettings? input, out string? problem)
    {
        problem = null;
        var defaults = PlanSettings.Default;
        if (input is null) return defaults;

        TimeOnly? Parse(string? value, string what, ref string? error)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            if (TryTime(value, out var time)) return time;
            error ??= $"The {what} time is not HH:mm.";
            return null;
        }

        string? error = null;
        var settings = new PlanSettings(
            input.FocusMinutes ?? defaults.FocusMinutes,
            input.ShortBreakMinutes ?? defaults.ShortBreakMinutes,
            input.LongBreakMinutes ?? defaults.LongBreakMinutes,
            input.LongBreakEvery ?? defaults.LongBreakEvery,
            Parse(input.DayStart, "start", ref error),
            Parse(input.DayEnd, "end", ref error),
            Parse(input.LunchStart, "lunch", ref error),
            input.LunchMinutes ?? defaults.LunchMinutes);

        problem = error ?? settings.Problem();
        return problem is null ? settings : null;
    }

    private static ApiRecurringEvent ToApi(RecurringEvent r) =>
        new(r.Id, r.Title, DayName(r.Day), Time(r.Start), Time(r.End), r.Notes);

    private static ApiPlanBlock ToApi(PlanBlock b) =>
        new(Time(b.Start), Time(b.End), b.Kind.ToString().ToLowerInvariant(), b.Title, b.TaskId);

    private static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static bool TryTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value ?? "", ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    private static string DayName(DayOfWeek day) => day.ToString().ToLowerInvariant();

    private static bool TryDay(string? value, out DayOfWeek day) =>
        Enum.TryParse(value, ignoreCase: true, out day) && Enum.IsDefined(day);

    private static IResult Problem(string title) =>
        Results.BadRequest(new { title });
}
