using FocusTool.Contracts.Insight;
using FocusTool.Core.Rules;
using FocusTool.Core.Storage;
using FocusTool.Enforcement;
using FocusTool.Enforcement.Browser;
using FocusTool.Time;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FocusTool.Api.Enforcement;

/// <summary>What the extension is told is blocked right now. Matches the extension's shape.</summary>
public sealed record ExtensionView(string[] BlockedWebsites, string[] SafeSearchWebsites, string[] TamedWebsites);

/// <param name="Browser">
/// <c>edge</c> or <c>chrome</c>: which browser this extension runs in. Older builds
/// sent none, and are taken to be Edge, the only browser they ran in.
/// </param>
public sealed record HeartbeatBody(string? InstallId, string? Family, string? Browser = null);

public sealed record BlockedBody(string? Pattern);

/// <summary>What the block page states: the rule, and when it next opens.</summary>
/// <param name="OpensAtLocal">Local wall-clock time, or null when it never opens.</param>
public sealed record BlockedPageView(string Pattern, string Tier, DateTime? OpensAtLocal);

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
        group.MapPost("/blocked", Blocked);

        return routes;
    }

    /// <summary>
    /// A page was blocked. Records it, and answers with what the block page shows.
    /// </summary>
    /// <remarks>
    /// Only a pattern that is a website rule right now is accepted, so nothing can
    /// fill the log with names that were never blocked. Only the pattern is kept,
    /// never the address that was visited.
    ///
    /// Recorded on the schedule clock rather than trusted time alone, because a
    /// blocked visit with no network is still a blocked visit, and the scoreboard
    /// quietly reading zero offline is the failure it most has to avoid.
    /// </remarks>
    private static async Task<IResult> Blocked(
        BlockedBody body,
        RuleProposalService proposals,
        ScheduleClock schedule,
        IInsightSink insight,
        IFocusGate focus,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(body.Pattern) || body.Pattern.Length > 2048) return Results.BadRequest();

        var snapshot = await proposals.GetCurrentAsync(cancellationToken);
        var reading = schedule.Now();
        var localNow = reading.Utc.ToLocalTime().DateTime;
        var focusUntil = focus.ActiveUntilUtc(reading.Utc);
        var rules = focus.Apply(snapshot.Rules, reading.Utc);
        var target = new TargetKey(RuleKind.Website, body.Pattern);
        if (rules.StrictestTier(target) is not { } tier) return Results.NotFound();

        await insight.RecordAsync(
            new InsightEvent(
                Guid.NewGuid(),
                reading.Utc,
                EnforcementInsightKinds.Category,
                EnforcementInsightKinds.BlockTriggered,
                new Dictionary<string, string> { ["pattern"] = body.Pattern }),
            cancellationToken);

        // Blocked only by the focus session: it opens when the session's block ends.
        var opens = snapshot.Rules.StrictestTier(target) is null && focusUntil is { } ends
            ? ends.ToLocalTime().DateTime
            : EnforcementPlan.NextOpening(rules, target, localNow);

        return Results.Ok(new BlockedPageView(body.Pattern, tier.ToString().ToLowerInvariant(), opens));
    }

    private static async Task<IResult> GetPlan(
        HttpContext context,
        RuleProposalService proposals,
        ScheduleClock schedule,
        IBreakGate breaks,
        IFocusGate focus,
        ExtensionSeen seen,
        CancellationToken cancellationToken)
    {
        var snapshot = await proposals.GetCurrentAsync(cancellationToken);

        // The same lift the enforcement loop applies, so the extension lets go of a
        // site at the same moment the browser policy does.
        var rules = await breaks.IsBreakActiveAsync(cancellationToken)
            ? Core.Breaks.BreakEffect.Lift(snapshot.Rules)
            : snapshot.Rules;

        // The same schedule clock the reconciler uses, so the extension, the browser
        // policy and the desktop app never disagree about whether a window is open.
        var reading = schedule.Now();
        rules = focus.Apply(rules, reading.Utc);
        var plan = EnforcementPlan.For(rules, reading.Utc.ToLocalTime().DateTime);

        // Only for the status screen; see ExtensionSeen for why it decides nothing.
        seen.Record(context.Request.Headers.UserAgent.ToString(), reading.Utc);

        return Results.Ok(new ExtensionView(
            [.. plan.BlockedWebsites],
            [.. plan.SafeSearchWebsites],
            [.. plan.TamedWebsites]));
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

        liveness.RecordBeat(ManagedBrowser.FromKey(body.Browser));
        return Results.NoContent();
    }

    /// <summary>
    /// The extension's uninstall address. Edge opens it the moment the extension is
    /// removed, which locks the browser down at once instead of after the check-ins
    /// go stale. Anyone calling it only tightens things, so it needs no secret.
    /// </summary>
    private static IResult Removed(string? browser, ExtensionLiveness liveness)
    {
        var managed = ManagedBrowser.FromKey(browser);
        liveness.RecordRemoved(managed);

        var html =
            $"""
            <!doctype html><meta charset="utf-8"><title>Focus Tool</title>
            <body style="font:15px/1.6 system-ui;background:#16171a;color:#d8d9dc;display:grid;place-items:center;height:100vh;margin:0">
            <div style="max-width:32rem;padding:24px"><b style="letter-spacing:.15em">EXTENSION REMOVED</b>
            <p>{managed.Name} is limited to the extensions page until the Focus Tool extension is loaded again from
            <code>C:\Program Files\FocusTool\extension</code>.</p></div>
            """;

        return Results.Content(html, "text/html");
    }
}
