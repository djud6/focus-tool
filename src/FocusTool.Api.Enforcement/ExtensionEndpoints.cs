using System.Collections.Concurrent;
using FocusTool.Core.Storage;
using FocusTool.Enforcement;
using FocusTool.Time;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FocusTool.Api.Enforcement;

/// <summary>What the extension is told is blocked right now. Matches the extension's shape.</summary>
public sealed record ExtensionView(string[] BlockedWebsites, string[] SafeSearchWebsites);

public sealed record HeartbeatBody(string? InstallId, string? Family);

/// <summary>
/// Records that an extension install is alive.
/// </summary>
/// <remarks>
/// The service later compares the number of running browser processes against the
/// number of recent heartbeats, so a browser running without the extension shows up as
/// a process with no beat. In memory on purpose: liveness is about now, and a heartbeat
/// that outlived a restart would be a stale claim that a browser is protected when it
/// may not be.
/// </remarks>
public sealed class HeartbeatTracker
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _beats = new(StringComparer.Ordinal);

    public void Record(string installId, DateTimeOffset at) => _beats[installId] = at;

    /// <summary>How many installs have beaten since <paramref name="since"/>.</summary>
    public int LiveCount(DateTimeOffset since) => _beats.Values.Count(at => at >= since);
}

public static class ExtensionEndpoints
{
    /// <summary>
    /// Maps the extension-facing endpoints.
    /// </summary>
    /// <remarks>
    /// These are deliberately outside the bearer-token check: the extension cannot hold
    /// the admin-only token, and none of this is secret. What it exposes is only what is
    /// already being enforced, and it is bound to loopback, so nothing off-machine can
    /// reach it. The plan endpoint is read-only and there is no endpoint here that
    /// loosens anything, which is what keeps it safe rather than the absence of a token.
    /// </remarks>
    public static IEndpointRouteBuilder MapExtensionEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/ext");

        group.MapGet("/plan", GetPlan);
        group.MapPost("/heartbeat", Heartbeat);
        group.MapGet("/updates.xml", UpdateFeed);

        return routes;
    }

    private static async Task<IResult> GetPlan(
        RuleProposalService proposals,
        ITrustedClock clock,
        CancellationToken cancellationToken)
    {
        var snapshot = await proposals.GetCurrentAsync(cancellationToken);
        var trustedNow = clock.TryGetNowUtc();

        // With no trusted clock, schedules cannot be judged, so the extension is told
        // the fail-closed set: everything restricted is blocked. Same rule the browser
        // policy and the reconciler follow, so all three agree during a time outage.
        var plan = trustedNow is null
            ? EnforcementPlan.FailClosed(snapshot.Rules)
            : EnforcementPlan.For(snapshot.Rules, trustedNow.Value.ToLocalTime().DateTime);

        return Results.Ok(new ExtensionView(
            [.. plan.BlockedWebsites],
            [.. plan.SafeSearchWebsites]));
    }

    private static IResult Heartbeat(HeartbeatBody body, HeartbeatTracker tracker, ITrustedClock clock)
    {
        if (string.IsNullOrWhiteSpace(body.InstallId)) return Results.BadRequest();

        // Timestamped by the trusted clock where available, so a moved system clock
        // cannot make a stale beat look recent. When untrusted, skip recording rather
        // than trust a timestamp that could be wrong.
        if (clock.TryGetNowUtc() is { } now) tracker.Record(body.InstallId, now);

        return Results.NoContent();
    }

    /// <summary>
    /// The Omaha update manifest the browser polls to install the extension.
    /// </summary>
    /// <remarks>
    /// A stub until the extension is packed and signed in the VM spike, which needs a
    /// browser to verify anyway. The shape is real so the wiring can be tested; the
    /// codebase URL and version get filled in when the CRX exists.
    /// </remarks>
    private static IResult UpdateFeed()
    {
        const string xml =
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <gupdate xmlns="http://www.google.com/update2/response" protocol="2.0">
              <!-- Populated during the extension packaging spike (VM). -->
            </gupdate>
            """;

        return Results.Text(xml, "application/xml");
    }
}
