using FocusTool.Core.Storage;
using FocusTool.Enforcement;
using FocusTool.Enforcement.Browser;
using FocusTool.Time;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FocusTool.Api.Enforcement;

/// <summary>What the extension is told is blocked right now. Matches the extension's shape.</summary>
public sealed record ExtensionView(string[] BlockedWebsites, string[] SafeSearchWebsites);

public sealed record HeartbeatBody(string? InstallId, string? Family);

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
        group.MapGet("/removed", Removed);

        return routes;
    }

    private static async Task<IResult> GetPlan(
        RuleProposalService proposals,
        ScheduleClock schedule,
        CancellationToken cancellationToken)
    {
        var snapshot = await proposals.GetCurrentAsync(cancellationToken);

        // The same schedule clock the reconciler uses, so the extension, the browser
        // policy and the desktop app never disagree about whether a window is open.
        var reading = schedule.Now();
        var plan = EnforcementPlan.For(snapshot.Rules, reading.Utc.ToLocalTime().DateTime);

        return Results.Ok(new ExtensionView(
            [.. plan.BlockedWebsites],
            [.. plan.SafeSearchWebsites]));
    }

    /// <summary>A check-in from the running extension.</summary>
    /// <remarks>
    /// Timed on the monotonic clock inside ExtensionLiveness, not trusted time, so a
    /// check-in counts offline and after a reboot with no network. A check-in alone
    /// is not trusted to mean the extension is installed; see ExtensionLiveness.
    /// </remarks>
    private static IResult Heartbeat(HeartbeatBody body, ExtensionLiveness liveness)
    {
        if (string.IsNullOrWhiteSpace(body.InstallId)) return Results.BadRequest();

        liveness.RecordBeat();
        return Results.NoContent();
    }

    /// <summary>
    /// The extension's uninstall address. Edge opens it the moment the extension is
    /// removed, which locks the browser down at once instead of after the check-ins
    /// go stale. Anyone calling it only tightens things, so it needs no secret.
    /// </summary>
    private static IResult Removed(ExtensionLiveness liveness)
    {
        liveness.RecordRemoved();

        const string html =
            """
            <!doctype html><meta charset="utf-8"><title>Focus Tool</title>
            <body style="font:15px/1.6 system-ui;background:#16171a;color:#d8d9dc;display:grid;place-items:center;height:100vh;margin:0">
            <div style="max-width:32rem;padding:24px"><b style="letter-spacing:.15em">EXTENSION REMOVED</b>
            <p>Edge is limited to the extensions page until the Focus Tool extension is loaded again from
            <code>C:Program FilesFocusToolextension</code>.</p></div>
            """;

        return Results.Content(html, "text/html");
    }
}
