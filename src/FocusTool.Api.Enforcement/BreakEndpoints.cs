using System.Collections.Immutable;
using System.Globalization;
using FocusTool.Core.Breaks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FocusTool.Api.Enforcement;

public sealed record ApiBreakSettings(int LengthMinutes, int?[] WaitMinutes);

public sealed record ApiBreakSettingsResult(string Outcome, string? EffectiveAtLocal);

public sealed record ApiBreakRequest(string? Reason, int? Minutes);

public sealed record ApiBreakStatus(
    string State,
    bool Planned,
    string? Reason,
    long? WaitRemainingSeconds,
    long? RemainingSeconds,
    int TakenInLastSevenDays,
    int? NextWaitMinutes,
    string? NextWaitUntilLocal,
    string EarliestPlannedStartLocal,
    ApiBreakSettings Settings,
    ApiBreakSettings? PendingSettings,
    string? PendingSettingsEffectiveAtLocal);

public sealed record ApiPlannedBreakInput(string? StartLocal, string? EndLocal, string? Note);

public sealed record ApiPlannedBreak(Guid Id, string StartLocal, string EndLocal, string? Note, bool Running);

/// <summary>The break endpoints. See <see cref="BreakService"/> and the contract.</summary>
public static class BreakEndpoints
{
    public static IEndpointRouteBuilder MapBreakEndpoints(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api/breaks");

        api.MapGet("", Get);
        api.MapPost("", Request);
        api.MapDelete("/current", CancelCurrent);
        api.MapGet("/planned", ListPlanned);
        api.MapPost("/planned", Book);
        api.MapDelete("/planned/{breakId:guid}", CancelPlanned);
        api.MapPut("/settings", ChangeSettings);

        return routes;
    }

    private static async Task<IResult> Get(BreakService breaks, CancellationToken cancellationToken) =>
        Results.Ok(ToApi(await breaks.GetAsync(cancellationToken)));

    private static async Task<IResult> Request(
        ApiBreakRequest body,
        BreakService breaks,
        CancellationToken cancellationToken)
    {
        var result = await breaks.RequestAsync(body.Reason, body.Minutes, cancellationToken);

        return result switch
        {
            BreakRequestResult.Accepted accepted => Results.Ok(ToApi(accepted.Status)),
            BreakRequestResult.Invalid invalid => Problem(invalid.Problem),
            _ => Results.Conflict()
        };
    }

    private static async Task<IResult> CancelCurrent(BreakService breaks, CancellationToken cancellationToken)
    {
        await breaks.CancelCurrentAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ListPlanned(BreakService breaks, CancellationToken cancellationToken)
    {
        var planned = await breaks.GetPlannedAsync(cancellationToken);
        return Results.Ok(planned.Select(p => ToApi(p.Break, p.Running)).ToArray());
    }

    private static async Task<IResult> Book(
        ApiPlannedBreakInput body,
        BreakService breaks,
        CancellationToken cancellationToken)
    {
        if (!TryParseLocal(body.StartLocal, out var start) || !TryParseLocal(body.EndLocal, out var end))
        {
            return Problem("Give startLocal and endLocal as local times, such as 2026-10-25T00:00:00.");
        }

        var result = await breaks.BookAsync(start, end, body.Note, cancellationToken);

        return result switch
        {
            PlannedBreakResult.Booked booked => Results.Created(
                $"/api/breaks/planned/{booked.Break.Id:D}",
                ToApi(booked.Break, running: false)),
            PlannedBreakResult.Invalid invalid => Problem(invalid.Problem),
            _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    private static async Task<IResult> CancelPlanned(
        Guid breakId,
        BreakService breaks,
        CancellationToken cancellationToken) =>
        await breaks.CancelPlannedAsync(breakId, cancellationToken) ? Results.NoContent() : Results.NotFound();

    private static async Task<IResult> ChangeSettings(
        ApiBreakSettings body,
        BreakService breaks,
        CancellationToken cancellationToken)
    {
        var proposed = new BreakSettings(body.LengthMinutes, [.. body.WaitMinutes ?? []]);
        var result = await breaks.ChangeSettingsAsync(proposed, cancellationToken);

        return result switch
        {
            BreakSettingsResult.Applied => Results.Ok(new ApiBreakSettingsResult("applied", null)),
            BreakSettingsResult.Pending pending => Results.Ok(
                new ApiBreakSettingsResult("pending", Local(pending.EffectiveAtLocal))),
            BreakSettingsResult.Invalid invalid => Problem(invalid.Problem),
            _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    private static ApiBreakStatus ToApi(BreakStatus status) => new(
        status.State.ToString().ToLowerInvariant(),
        status.Planned,
        status.Reason,
        Seconds(status.WaitRemaining),
        Seconds(status.Remaining),
        status.TakenInLastSevenDays,
        status.NextWaitMinutes,
        status.NextWaitUntilLocal is { } until ? Local(until) : null,
        Local(status.EarliestPlannedStartLocal),
        ToApi(status.Settings),
        status.PendingSettings is { } pending ? ToApi(pending) : null,
        status.PendingSettingsEffectiveAtLocal is { } at ? Local(at) : null);

    private static ApiBreakSettings ToApi(BreakSettings settings) =>
        new(settings.LengthMinutes, [.. settings.WaitMinutes]);

    private static ApiPlannedBreak ToApi(Core.Storage.PlannedBreakRecord planned, bool running) =>
        new(planned.Id, Local(planned.StartLocal), Local(planned.EndLocal), planned.Note, running);

    // Rounded up, so a countdown never shows zero while there is still time left.
    private static long? Seconds(TimeSpan? value) =>
        value is { } span ? (long)Math.Ceiling(Math.Max(0, span.TotalSeconds)) : null;

    /// <summary>Local wall-clock time with no offset, as the contract specifies.</summary>
    public static string Local(DateTime value) =>
        value.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    private static bool TryParseLocal(string? value, out DateTime local)
    {
        local = default;
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return false;

        // An offset or Z would make this an instant, not a wall-clock time.
        if (parsed.Kind != DateTimeKind.Unspecified) return false;

        local = parsed;
        return true;
    }

    private static IResult Problem(string detail) =>
        Results.BadRequest(new ApiProblem("The break request is not valid.", StatusCodes.Status400BadRequest, detail));
}
