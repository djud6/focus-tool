using FocusTool.Insight;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FocusTool.Api.Insight;

public sealed record ApiInsightDay(
    DateOnly Date,
    int TasksPlanned,
    int TasksCompleted,
    int BlocksTriggered,
    int UnlockRequestsOpened,
    int UnlockRequestsAbandoned,
    int TamperEvents,
    int PomodoroSessionsCompleted);

public sealed record ApiBlockCounts(int Today, int ThisWeek, double FourWeekMean);

public sealed record ApiTrendPoint(DateOnly PeriodStart, double Value, int SampleSize);

public sealed record ApiTrendSeries(ApiTrendPoint[] Points);

public sealed record ApiInsightTrends(
    DateOnly From,
    DateOnly To,
    ApiTrendSeries CompletionRate,
    ApiTrendSeries BlockerReliance);

/// <summary>
/// The scoreboard, read-only.
/// </summary>
/// <remarks>
/// This is the one place the blocker and the personal modules meet, and it meets
/// them by reading. There is no write path here and no endpoint that changes
/// anything, which is what keeps the crossing point from becoming a back door
/// between two sides that are otherwise forbidden from seeing each other.
/// </remarks>
public static class InsightEndpoints
{
    public static IEndpointRouteBuilder MapInsightEndpoints(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api/insight");

        api.MapGet("/daily", GetDaily);
        api.MapGet("/trends", GetTrends);

        // For the extension's block page, which cannot hold the token. Counts of
        // blocked visits are not secret, and this, like everything here, only reads.
        routes.MapGet("/ext/block-counts", GetBlockCounts);

        return routes;
    }

    private static async Task<IResult> GetBlockCounts(
        string? pattern,
        Scoreboard scoreboard,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > 2048) return Results.BadRequest();

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, EffectiveTimeZone).DateTime);
        var counts = await scoreboard.BlockCountsAsync(pattern, today, EffectiveTimeZone, cancellationToken);

        return Results.Ok(new ApiBlockCounts(counts.Today, counts.ThisWeek, counts.FourWeekMean));
    }

    private static async Task<IResult> GetDaily(
        DateOnly from,
        DateOnly to,
        Scoreboard scoreboard,
        CancellationToken cancellationToken)
    {
        if (!TryValidate(from, to, out var problem)) return problem;

        var days = await scoreboard.DailyAsync(from, to, EffectiveTimeZone, cancellationToken);

        return Results.Ok(days.Select(d => new ApiInsightDay(
            d.Date,
            d.TasksPlanned,
            d.TasksCompleted,
            d.BlocksTriggered,
            d.UnlockRequestsOpened,
            d.UnlockRequestsAbandoned,
            d.TamperEvents,
            d.PomodoroSessionsCompleted)).ToArray());
    }

    private static async Task<IResult> GetTrends(
        DateOnly from,
        DateOnly to,
        Scoreboard scoreboard,
        CancellationToken cancellationToken)
    {
        if (!TryValidate(from, to, out var problem)) return problem;

        var trends = await scoreboard.TrendsAsync(from, to, EffectiveTimeZone, cancellationToken);

        return Results.Ok(new ApiInsightTrends(
            trends.From,
            trends.To,
            ToApi(trends.CompletionRate),
            ToApi(trends.BlockerReliance)));
    }

    private static ApiTrendSeries ToApi(TrendSeries series) => new(
        series.Points.Select(p => new ApiTrendPoint(p.PeriodStart, p.Value, p.SampleSize)).ToArray());

    /// <summary>
    /// Caps the range, because a rollup walks every event in it.
    /// </summary>
    /// <remarks>
    /// Three years is far more than any question worth asking of this data, and it
    /// stops an accidental request for the whole of time from stalling the service
    /// that is also running enforcement.
    /// </remarks>
    private static bool TryValidate(DateOnly from, DateOnly to, out IResult problem)
    {
        if (to < from)
        {
            problem = Results.BadRequest(new
            {
                title = "The range is inverted.",
                detail = "'to' must be on or after 'from'."
            });
            return false;
        }

        if (to.DayNumber - from.DayNumber > 365 * 3)
        {
            problem = Results.BadRequest(new
            {
                title = "The range is too long.",
                detail = "Request at most three years at a time."
            });
            return false;
        }

        problem = Results.Empty;
        return true;
    }

    // Placeholder until delayed timezone adoption lands, at which point this reads
    // the effective zone rather than the system one. The parameter already exists
    // on the scoreboard so that change touches nothing else.
    private static TimeZoneInfo EffectiveTimeZone => TimeZoneInfo.Local;
}
