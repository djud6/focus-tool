using FocusTool.Time;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FocusTool.Api.Enforcement;

/// <param name="ActiveUntilUtc">When the running focus block ends, or null when none is running.</param>
/// <param name="ActivePatterns">What the running block holds, which can differ from the list after an edit.</param>
public sealed record ApiFocus(string[] Patterns, DateTimeOffset? ActiveUntilUtc, string[] ActivePatterns);

public sealed record ApiFocusList(string[] Patterns);

public static class FocusEndpoints
{
    /// <summary>Maps the focus list. A block starts only from a work session, never from here.</summary>
    public static IEndpointRouteBuilder MapFocusEndpoints(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api/focus");

        api.MapGet("", Get);
        api.MapPut("/list", SetList);

        return routes;
    }

    private static IResult Get(FocusService focus, IScheduleClock clock) =>
        Results.Ok(View(focus, clock));

    private static IResult SetList(ApiFocusList body, FocusService focus, IScheduleClock clock)
    {
        if (focus.SetList(body.Patterns ?? []) is { } problem)
        {
            return Results.Problem(title: problem, statusCode: StatusCodes.Status400BadRequest);
        }

        return Results.Ok(View(focus, clock));
    }

    private static ApiFocus View(FocusService focus, IScheduleClock clock)
    {
        var state = focus.Current;
        var until = focus.ActiveUntilUtc(clock.Now().Utc);

        return new ApiFocus([.. state.Patterns], until, until is null ? [] : [.. state.ActivePatterns]);
    }
}
