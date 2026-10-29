using System.Globalization;
using System.Text.Json;
using FocusTool.Personal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FocusTool.Api.Personal;

// Wire shapes, matching contracts/openapi.yaml. Times of day are "HH:mm" strings and
// days are lowercase names, the same as rule windows.
public sealed record ApiIntakeAttachment(string? Name, string? MediaType, string? DataBase64);

public sealed record ApiIntakeInput(string? Text, ApiIntakeAttachment[]? Attachments = null);

public sealed record ApiTaskDraft(string Title, int? EstimateMinutes, string? Notes, DateOnly? DueDate);

public sealed record ApiEventDraft(string Title, string Day, string Start, string End, string? Notes);

public sealed record ApiIntakeResult(
    string Source,
    ApiTaskDraft[] Tasks,
    ApiEventDraft[] Events,
    string? Notice);

/// <param name="Provider">groq or anthropic; null when AI reading is off.</param>
/// <param name="Model">The model used; null when AI reading is off.</param>
public sealed record ApiAiIntakeStatus(bool Configured, string? Provider, string? Model);

public sealed record ApiAiIntakeInput(string? Provider, string? ApiKey, string? Model = null);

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
    public const int MaxAttachments = 3;

    public const int MaxAttachmentBytes = 10 * 1024 * 1024;

    public const int MaxTextLength = 20_000;

    /// <summary>
    /// Three 10 MB files as base64 come to 40 MB, plus the text and the JSON around it.
    /// Raised on this route only; everything else keeps the server's default.
    /// </summary>
    public const long MaxIntakeBodyBytes = 45L * 1024 * 1024;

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
        api.MapGet("/intake/ai", GetAiIntake);
        api.MapPut("/intake/ai", PutAiIntake);
        api.MapDelete("/intake/ai", DeleteAiIntake);

        api.MapGet("/calendar/recurring", GetRecurring);
        api.MapPost("/calendar/recurring", CreateRecurring);
        api.MapDelete("/calendar/recurring/{eventId:guid}", DeleteRecurring);

        api.MapPost("/plan/draft", Draft);
        api.MapGet("/plan", GetPlan);
        api.MapPut("/plan", SavePlan);

        return routes;
    }

    /// <summary>The first registered extractor that can read the request does.</summary>
    /// <remarks>
    /// The body is read here rather than bound, so the size limit can be raised for
    /// this route before anything reads it. Attachments come as base64 in JSON rather
    /// than multipart: three PDFs at most, so the overhead is small, and the UI and the
    /// desktop bridge only have to speak one format.
    /// </remarks>
    private static async Task<IResult> Intake(
        HttpContext context,
        IEnumerable<ITaskExtractor> extractors,
        CancellationToken cancellationToken)
    {
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = MaxIntakeBodyBytes;
        }

        ApiIntakeInput? input;
        try
        {
            input = await context.Request.ReadFromJsonAsync<ApiIntakeInput>(cancellationToken);
        }
        catch (JsonException)
        {
            return Problem("The request is not valid JSON.");
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return Problem("That is too much to read at once. Attach at most three PDFs of 10 MB each.",
                StatusCodes.Status413PayloadTooLarge);
        }

        if (input is null) return Problem("Write at least one thing to do.");

        var (request, problem) = ReadIntake(input);
        if (problem is not null) return problem;

        if (extractors.FirstOrDefault(e => e.CanRead(request!)) is not { } extractor)
        {
            return Problem("Nothing here can read that.");
        }

        var result = await extractor.ExtractAsync(request!, cancellationToken);

        return Results.Ok(new ApiIntakeResult(
            result.Source,
            [.. result.Tasks.Select(t => new ApiTaskDraft(t.Title, t.EstimateMinutes, t.Notes, t.DueDate))],
            [.. result.Events.Select(e => new ApiEventDraft(e.Title, DayName(e.Day), Time(e.Start), Time(e.End), e.Notes))],
            result.Notice));
    }

    /// <summary>Checks the input and decodes the attachments, or says what is wrong.</summary>
    private static (IntakeRequest? Request, IResult? Problem) ReadIntake(ApiIntakeInput input)
    {
        var text = input.Text ?? "";
        var given = input.Attachments ?? [];

        if (text.Length > MaxTextLength) return (null, Problem("That is more than 20,000 characters. Split it up."));
        if (given.Length > MaxAttachments) return (null, Problem("Attach at most three files at once."));
        if (string.IsNullOrWhiteSpace(text) && given.Length == 0) return (null, Problem("Write at least one thing to do."));

        var attachments = new List<IntakeAttachment>();
        foreach (var file in given)
        {
            var name = string.IsNullOrWhiteSpace(file.Name) ? "attachment.pdf" : file.Name.Trim();
            if (name.Length > 200) name = name[..200];

            if (!string.Equals(file.MediaType, "application/pdf", StringComparison.OrdinalIgnoreCase))
            {
                return (null, Problem($"\"{name}\" is not a PDF. Only PDFs can be attached."));
            }

            var data = file.DataBase64 ?? "";

            // Checked on the encoded length first, so an oversized file is refused
            // before it is decoded into memory.
            if ((long)data.Length / 4 * 3 > MaxAttachmentBytes + 2)
            {
                return (null, Problem($"\"{name}\" is over 10 MB.", StatusCodes.Status413PayloadTooLarge));
            }

            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(data);
            }
            catch (FormatException)
            {
                return (null, Problem($"\"{name}\" could not be read. Attach it again."));
            }

            if (bytes.Length > MaxAttachmentBytes)
            {
                return (null, Problem($"\"{name}\" is over 10 MB.", StatusCodes.Status413PayloadTooLarge));
            }

            // A PDF starts with "%PDF-". Anything else would only waste a model call.
            if (!bytes.AsSpan().StartsWith("%PDF-"u8))
            {
                return (null, Problem($"\"{name}\" is not a PDF. Only PDFs can be attached."));
            }

            attachments.Add(new IntakeAttachment(name, "application/pdf", bytes));
        }

        return (new IntakeRequest(text, attachments), null);
    }

    /// <summary>Whether AI reading is on, and with what. Never includes the key.</summary>
    private static IResult GetAiIntake(HttpContext context) =>
        Results.Ok(ToApi(context.RequestServices.GetService<IAiIntakeSettings>()?.State ?? AiIntakeState.Off));

    /// <summary>Stores a provider, key and model, which turns AI reading on.</summary>
    /// <remarks>
    /// The key is checked only for its shape, not by calling the service: saving a key
    /// should not spend anything or depend on the network, and a wrong key shows itself
    /// on the first read, which then falls back to the line reader and says so.
    /// </remarks>
    private static IResult PutAiIntake(ApiAiIntakeInput input, HttpContext context)
    {
        if (context.RequestServices.GetService<IAiIntakeSettings>() is not { } settings)
        {
            return Problem("AI reading is not available in this build.", StatusCodes.Status404NotFound);
        }

        var provider = input.Provider?.Trim().ToLowerInvariant();
        if (!AiProviders.IsKnown(provider))
        {
            return Problem("Choose groq or anthropic.");
        }

        var key = input.ApiKey?.Trim() ?? "";
        var prefix = AiProviders.KeyPrefix(provider!);
        if (!key.StartsWith(prefix, StringComparison.Ordinal) || key.Length > 512 || key.Any(char.IsWhiteSpace))
        {
            var name = provider == AiProviders.Groq ? "a Groq" : "an Anthropic";
            return Problem($"That does not look like {name} API key. They start with {prefix}.");
        }

        var model = string.IsNullOrWhiteSpace(input.Model) ? null : input.Model.Trim();
        if (model is not null && (model.Length > 100 || !model.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or ':' or '/')))
        {
            return Problem("That model name is not valid. Leave it empty for the default.");
        }

        settings.Configure(provider!, key, model);

        return Results.Ok(ToApi(settings.State));
    }

    /// <summary>Removes the key, which turns AI reading off. Removing nothing is not an error.</summary>
    private static IResult DeleteAiIntake(HttpContext context)
    {
        context.RequestServices.GetService<IAiIntakeSettings>()?.Clear();
        return Results.NoContent();
    }

    private static ApiAiIntakeStatus ToApi(AiIntakeState state) =>
        state.Configured ? new(true, state.Provider, state.Model) : new(false, null, null);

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

    private static IResult Problem(string title) => Problem(title, StatusCodes.Status400BadRequest);

    private static IResult Problem(string title, int status) =>
        Results.Json(new { title, status }, statusCode: status);
}
