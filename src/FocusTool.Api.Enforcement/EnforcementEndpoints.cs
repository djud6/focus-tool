using System.Reflection;
// Aliased because "FocusTool.Enforcement" and this project's own
// "FocusTool.Api.Enforcement" are otherwise ambiguous from inside this namespace.
using EnforcementLock = FocusTool.Enforcement.CommitmentLock;
using EnforcementSwitch = FocusTool.Enforcement.EnforcementSwitch;
using ManagedBrowser = FocusTool.Enforcement.Browser.ManagedBrowser;
using FocusTool.Core.Storage;
using FocusTool.Time;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FocusTool.Api.Enforcement;

public static class EnforcementEndpoints
{
    /// <summary>
    /// Maps every enforcement endpoint.
    /// </summary>
    /// <remarks>
    /// Read the routes and notice what is absent. There is no delete-a-rule route,
    /// no widen-a-window route, and no lower-a-tier route. The single write path
    /// for rules is the proposal route, which hands the decision to the classifier.
    /// A UI bug, or a UI someone else wrote, cannot loosen anything because there
    /// is nothing to call.
    /// </remarks>
    public static IEndpointRouteBuilder MapEnforcementEndpoints(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api");

        api.MapGet("/status", GetStatus);
        api.MapPut("/enforcement", SetEnforcement);

        api.MapGet("/rules", GetRules);
        api.MapPost("/rules/classify", Classify);
        api.MapPost("/rules/proposal", Submit);

        api.MapGet("/lock", GetLock);
        api.MapPost("/lock", SetCode);
        api.MapPost("/lock/attempt", AttemptCode);

        api.MapGet("/uninstall", GetUninstall);
        api.MapPost("/uninstall", RequestUninstall);
        api.MapDelete("/uninstall", AbandonUninstall);

        api.MapGet("/unlock-requests", ListRequests);
        api.MapGet("/unlock-requests/{requestId:guid}", GetRequest);
        api.MapDelete("/unlock-requests/{requestId:guid}", AbandonRequest);

        return routes;
    }

    private static IResult GetStatus(ITrustedClock clock, EnforcementSwitch enforcement, ExtensionSeen extensions)
    {
        var status = clock.Status;
        var seen = extensions.LastSeen();

        return Results.Ok(new ApiStatus(
            EnforcementActive: enforcement.Enabled,
            EnforcementSwitchable: enforcement.Switchable,
            TrustedTime: status.State == TrustedTimeState.Trusted ? "trusted" : "untrusted",
            TrustedNowUtc: clock.TryGetNowUtc(),
            AgreeingTimeSources: status.AgreeingSources,
            // Delayed timezone adoption is not built yet, so the effective zone is
            // simply the system one and nothing is ever pending. When that lands,
            // these two fields start to differ and the UI already handles it.
            EffectiveTimeZone: TimeZoneInfo.Local.Id,
            PendingTimeZone: null,
            PendingTimeZoneAdoptsAtTrustedUtc: null,
            ServiceVersion: ServiceVersion,
            Extensions: new ApiExtensionSeen(
                seen.EdgeUtc,
                seen.ChromeUtc,
                EdgeInstalledAutomatically: ManagedBrowser.Edge.StoreExtensionId is not null,
                ChromeInstalledAutomatically: ManagedBrowser.Chrome.StoreExtensionId is not null)));
    }

    /// <summary>
    /// The app's on/off switch for blocking.
    /// </summary>
    /// <remarks>
    /// The one route that loosens without a wait, and it exists only on a service the
    /// installer made switchable. Everywhere else it refuses, so a development run or
    /// a committed install still has nothing to call.
    /// </remarks>
    private static IResult SetEnforcement(ApiEnforcementSwitch request, EnforcementSwitch enforcement)
    {
        if (!enforcement.Switchable)
        {
            return Results.Problem(
                title: "Blocking cannot be switched on this service.",
                statusCode: StatusCodes.Status409Conflict);
        }

        enforcement.Set(request.Enabled);
        return Results.Ok(new ApiEnforcementSwitch(enforcement.Enabled));
    }

    private static async Task<IResult> GetRules(RuleProposalService proposals, CancellationToken cancellationToken)
    {
        var snapshot = await proposals.GetCurrentAsync(cancellationToken);

        return Results.Ok(snapshot.ToApi());
    }

    private static async Task<IResult> Classify(
        ApiRuleSetProposal proposal,
        RuleProposalService proposals,
        IScheduleClock schedule,
        CancellationToken cancellationToken)
    {
        if (!TryMap(proposal, out var rules, out var problem)) return problem;

        var classification = await proposals.ClassifyAsync(rules, cancellationToken);

        return Results.Ok(classification.ToApi(LocalNow(schedule)));
    }

    private static async Task<IResult> Submit(
        ApiRuleSetProposal proposal,
        RuleProposalService proposals,
        IScheduleClock schedule,
        IUnlockAuthority authority,
        CancellationToken cancellationToken)
    {
        if (!TryMap(proposal, out var rules, out var problem)) return problem;

        var result = await proposals.SubmitAsync(rules, proposal.BaseVersion, cancellationToken);
        var localNow = LocalNow(schedule);

        return result switch
        {
            ProposalResult.Applied applied => Results.Ok(new ApiProposalApplied(
                "applied",
                applied.Classification.ToApi(localNow),
                applied.Snapshot.ToApi())),

            ProposalResult.Pending pending => Results.Accepted(
                $"/api/unlock-requests/{pending.Request.Id}",
                new ApiProposalPending(
                    "pending",
                    pending.Classification.ToApi(localNow),
                    await ToApiAsync(
                        new PendingRequestView(pending.Request, pending.Classification),
                        authority,
                        cancellationToken))),

            ProposalResult.Rejected rejected => Results.UnprocessableEntity(
                new ApiProposalRejected("rejected", rejected.Classification.ToApi(localNow))),

            ProposalResult.VersionConflict conflict => Results.Conflict(new ApiProblem(
                "The rules changed since this proposal was built.",
                StatusCodes.Status409Conflict,
                $"Expected version '{conflict.ExpectedVersion}' but found '{conflict.ActualVersion}'. "
                + "Reload the current rules and submit again.")),

            _ => throw new InvalidOperationException($"Unhandled proposal result '{result.GetType().Name}'.")
        };
    }

    private static async Task<IResult> GetLock(CommitmentLockService locks, CancellationToken cancellationToken)
    {
        var status = await locks.GetStatusAsync(cancellationToken);

        return Results.Ok(new ApiLockState(
            status.CodeIsSet,
            status.EditWindowOpen,
            status.EditWindowClosesAtTrustedUtc));
    }

    private static async Task<IResult> SetCode(
        ApiSetCode body,
        CommitmentLockService locks,
        CancellationToken cancellationToken)
    {
        var result = await locks.SetCodeAsync(body.Code, cancellationToken);

        return result switch
        {
            SetCodeResult.Set => Results.NoContent(),

            SetCodeResult.NoEditWindow => Results.Conflict(new ApiProblem(
                "Rules are locked.",
                StatusCodes.Status409Conflict,
                "A new code can only be set while an edit window is open. Request a change and serve the wait first.")),

            _ => Results.BadRequest(new ApiProblem(
                "The code is too short.",
                StatusCodes.Status400BadRequest,
                $"A commitment code must be at least {EnforcementLock.MinimumCodeLength} characters."))
        };
    }

    /// <summary>
    /// Checks a code.
    /// </summary>
    /// <remarks>
    /// Returns the same body and the same status whatever happens, and the service
    /// behind it takes the same time either way. There is no attempt counter, no
    /// hint about how close the attempt was, and no rate-limit message, because a
    /// rate-limit message is itself a signal.
    /// </remarks>
    private static async Task<IResult> AttemptCode(
        ApiSetCode body,
        CommitmentLockService locks,
        CancellationToken cancellationToken)
    {
        var accepted = await locks.AttemptAsync(body.Code, cancellationToken);

        return Results.Ok(new ApiCodeAttemptResult(accepted));
    }

    private static async Task<IResult> GetUninstall(UninstallService uninstall, CancellationToken cancellationToken) =>
        Results.Ok(ToApi(await uninstall.AdvanceAsync(cancellationToken)));

    private static async Task<IResult> RequestUninstall(UninstallService uninstall, CancellationToken cancellationToken) =>
        Results.Ok(ToApi(await uninstall.RequestAsync(cancellationToken)));

    private static async Task<IResult> AbandonUninstall(UninstallService uninstall, CancellationToken cancellationToken)
    {
        await uninstall.AbandonAsync(cancellationToken);
        return Results.NoContent();
    }

    private static ApiUninstallStatus ToApi(UninstallStatus status) => new(
        status.State.ToString().ToLowerInvariant(),
        (long)status.Elapsed.TotalSeconds,
        (long)status.Required.TotalSeconds,
        status.ReadyWindowRemaining is { } remaining ? (long)remaining.TotalSeconds : null,
        status.RequestedAtTrustedUtc,
        status.TimeConfirmedOnline);

    private static async Task<IResult> ListRequests(
        RuleProposalService proposals,
        IUnlockAuthority authority,
        CancellationToken cancellationToken)
    {
        var requests = await proposals.ListRequestsAsync(cancellationToken);

        var views = new List<ApiUnlockRequest>(requests.Count);
        foreach (var request in requests) views.Add(await ToApiAsync(request, authority, cancellationToken));

        return Results.Ok(views);
    }

    private static async Task<IResult> GetRequest(
        Guid requestId,
        RuleProposalService proposals,
        IUnlockAuthority authority,
        CancellationToken cancellationToken)
    {
        var view = await proposals.GetRequestAsync(requestId, cancellationToken);

        return view is null ? Results.NotFound() : Results.Ok(await ToApiAsync(view, authority, cancellationToken));
    }

    private static async Task<IResult> AbandonRequest(
        Guid requestId,
        RuleProposalService proposals,
        CancellationToken cancellationToken)
    {
        var removed = await proposals.AbandonRequestAsync(requestId, cancellationToken);

        return removed ? Results.NoContent() : Results.NotFound();
    }

    private static DateTime LocalNow(IScheduleClock schedule) => schedule.Now().Utc.ToLocalTime().DateTime;

    private static async Task<ApiUnlockRequest> ToApiAsync(
        PendingRequestView view,
        IUnlockAuthority authority,
        CancellationToken cancellationToken)
    {
        var effectiveAt = authority is MorningUnlockAuthority morning
            ? await morning.EffectiveAtLocalAsync(view.Request.Id, cancellationToken)
            : null;

        return ToApi(view, effectiveAt);
    }

    private static ApiUnlockRequest ToApi(PendingRequestView view, DateTime? effectiveAtLocal) => new(
        view.Request.Id,
        view.Request.RequestedAtTrustedUtc,
        view.Request.ElapsedSeconds,
        (long)Core.Breaks.NextMorning.AtLeast.TotalSeconds,
        effectiveAtLocal is { } at ? BreakEndpoints.Local(at) : null,
        // A countdown only runs while there is a trusted instant to measure from.
        // Surfaced so the UI can say "paused" rather than showing a frozen number
        // that looks like a bug.
        CountdownRunning: view.Request.LastCreditedTrustedUtc is not null,
        view.Classification.ToApi(),
        view.Request.ProposedRules.Rules.ToApi());

    private static bool TryMap(ApiRuleSetProposal proposal, out Core.Rules.RuleSet rules, out IResult problem)
    {
        try
        {
            rules = proposal.ToDomain();
            problem = Results.Empty;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            // The domain constructor is the single authority on what a legal rule
            // is, so its message is the most accurate thing to return.
            rules = null!;
            problem = Results.BadRequest(new ApiProblem(
                "The proposed rules are not valid.",
                StatusCodes.Status400BadRequest,
                ex.Message));
            return false;
        }
    }

    private static string ServiceVersion { get; } =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0";
}
