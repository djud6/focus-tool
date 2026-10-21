using FocusTool.Contracts.Insight;
using FocusTool.Core.Rules;
using FocusTool.Core.Storage;
using FocusTool.Enforcement;
using FocusTool.Time;

namespace FocusTool.Api.Enforcement;

/// <summary>
/// A pending request together with what it would do to the rules as they stand now.
/// </summary>
/// <remarks>
/// The classification is recomputed on every read rather than stored with the
/// request, because the rules can be tightened while a request is waiting. A
/// request asking to unblock something that has since been tightened further is
/// asking for something different from what it was, and the user should see the
/// current answer rather than a week-old one.
/// </remarks>
public sealed record PendingRequestView(PendingUnlockRequest Request, ChangeClassification Classification);

public abstract record ProposalResult
{
    public sealed record Applied(ChangeClassification Classification, RuleSetSnapshot Snapshot) : ProposalResult;

    public sealed record Pending(ChangeClassification Classification, PendingUnlockRequest Request) : ProposalResult;

    public sealed record Rejected(ChangeClassification Classification) : ProposalResult;

    public sealed record VersionConflict(string ExpectedVersion, string ActualVersion) : ProposalResult;
}

/// <summary>
/// The only way rules ever change.
/// </summary>
/// <remarks>
/// Everything about restrictions funnels through <see cref="SubmitAsync"/>, and
/// the caller does not get to say what should happen to their proposal. The
/// classifier decides: a proposal permitting nothing new applies at once, one
/// permitting something new becomes a pending request, and one touching the
/// permanent tier is refused outright.
///
/// There is no method here that writes a loosening directly, and the rule store is
/// deliberately not exposed, so there is no way to reach around this. That is what
/// makes the API safe rather than the bearer token, which only keeps other local
/// processes out and does nothing against the machine's administrator.
///
/// <b>One pending request at a time.</b> Submitting a different proposal replaces
/// the pending one and restarts its seven days, which is the brief's rule that any
/// change to a request resets the clock. It also stops several loosenings being
/// queued up to mature together.
/// </remarks>
public sealed class RuleProposalService
{
    private readonly IRuleStore _ruleStore;
    private readonly IUnlockRequestStore _requestStore;
    private readonly ITrustedClock _clock;
    private readonly CommitmentLockService? _lock;
    private readonly IInsightSink? _insight;
    private readonly IUnlockAuthority _authority;

    /// <param name="authority">
    /// What decides when a wait is served. Defaults to measuring on this machine;
    /// the remote store replaces it once deployed.
    /// </param>
    public RuleProposalService(
        IRuleStore ruleStore,
        IUnlockRequestStore requestStore,
        ITrustedClock clock,
        CommitmentLockService? commitmentLock = null,
        IInsightSink? insight = null,
        IUnlockAuthority? authority = null)
    {
        _ruleStore = ruleStore ?? throw new ArgumentNullException(nameof(ruleStore));
        _requestStore = requestStore ?? throw new ArgumentNullException(nameof(requestStore));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _lock = commitmentLock;
        _insight = insight;
        _authority = authority ?? new LocalUnlockAuthority(requestStore, clock);
    }

    public Task<RuleSetSnapshot> GetCurrentAsync(CancellationToken cancellationToken = default) =>
        _ruleStore.LoadAsync(cancellationToken);

    /// <summary>
    /// Reports what a proposal would cost, changing nothing.
    /// </summary>
    /// <remarks>
    /// Records nothing at all, deliberately. This is what the edit screen calls
    /// while the user is still typing, so opening a form and closing it again must
    /// be incapable of resetting a countdown someone is six days into.
    /// </remarks>
    public async Task<ChangeClassification> ClassifyAsync(
        RuleSet proposed,
        CancellationToken cancellationToken = default)
    {
        var current = await _ruleStore.LoadAsync(cancellationToken).ConfigureAwait(false);

        return ChangeClassifier.Classify(current.Rules, proposed);
    }

    public async Task<ProposalResult> SubmitAsync(
        RuleSet proposed,
        string baseVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseVersion);

        var current = await _ruleStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        var classification = ChangeClassifier.Classify(current.Rules, proposed);

        if (classification.IsForbidden)
        {
            await RecordAsync(EnforcementInsightKinds.ForbiddenChangeRejected, cancellationToken).ConfigureAwait(false);
            return new ProposalResult.Rejected(classification);
        }

        if (classification.AppliesImmediately)
        {
            var applied = await ApplyAsync(proposed, baseVersion, classification, cancellationToken)
                .ConfigureAwait(false);

            // Unchanged proposals are not recorded: saving the same rules is not a
            // decision to restrict anything further.
            if (applied is ProposalResult.Applied && classification.Outcome == ChangeOutcome.Tightening)
            {
                await RecordAsync(EnforcementInsightKinds.RulesTightened, cancellationToken).ConfigureAwait(false);
            }

            return applied;
        }

        // An open edit window is a wait already served, or a machine not yet locked
        // for the first time. Either way the seven days do not apply again. Note
        // that the forbidden check above still ran: permanent stays permanent even
        // here, which is the one thing no window ever reopens.
        if (_lock is not null && await _lock.IsEditingOpenAsync(cancellationToken).ConfigureAwait(false))
        {
            return await ApplyAsync(proposed, baseVersion, classification, cancellationToken).ConfigureAwait(false);
        }

        return await HandleLooseningAsync(proposed, baseVersion, classification, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<ProposalResult> ApplyAsync(
        RuleSet proposed,
        string baseVersion,
        ChangeClassification classification,
        CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await _ruleStore.SaveAsync(proposed, baseVersion, cancellationToken).ConfigureAwait(false);
            return new ProposalResult.Applied(classification, snapshot);
        }
        catch (ConcurrentRuleModificationException conflict)
        {
            return new ProposalResult.VersionConflict(conflict.ExpectedVersion, conflict.ActualVersion);
        }
    }

    private async Task<ProposalResult> HandleLooseningAsync(
        RuleSet proposed,
        string baseVersion,
        ChangeClassification classification,
        CancellationToken cancellationToken)
    {
        var fingerprint = RuleSetFingerprint.Compute(proposed);

        var pending = (await _requestStore.ListAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault();

        if (pending is not null && string.Equals(pending.ProposalFingerprint, fingerprint, StringComparison.Ordinal))
        {
            var credited = await CreditAsync(pending, cancellationToken).ConfigureAwait(false);

            // The wait is served. Re-submitting the same proposal now applies it.
            //
            // Asked as its own question, never read off the cached elapsed figure.
            // With the remote store, that figure is display only: trusting it while
            // the server was unreachable would apply a change the server never
            // confirmed, which is the one thing the remote store exists to prevent.
            if (await _authority.IsServedAsync(credited, cancellationToken).ConfigureAwait(false))
            {
                var applied = await ApplyAsync(proposed, baseVersion, classification, cancellationToken)
                    .ConfigureAwait(false);

                if (applied is ProposalResult.Applied)
                {
                    await _requestStore.DeleteAsync(credited.Id, cancellationToken).ConfigureAwait(false);

                    // Spent after the local change succeeds, not before. If this
                    // fails, the stale served request left on the server authorises
                    // nothing new: resubmitting the same rules is already unchanged.
                    await _authority.ConsumedAsync(credited, cancellationToken).ConfigureAwait(false);
                    await RecordAsync(EnforcementInsightKinds.UnlockRequestCompleted, cancellationToken)
                        .ConfigureAwait(false);

                    // The wait has been served, so editing opens for a while. This
                    // is the point of the whole cycle: rules can now be changed
                    // freely, and are re-locked by setting a new blind code.
                    if (_lock is not null)
                    {
                        await _lock.OpenEditWindowAsync(cancellationToken).ConfigureAwait(false);
                    }
                }

                return applied;
            }

            // Unchanged proposal, so the clock keeps running rather than restarting.
            return new ProposalResult.Pending(classification, credited);
        }

        // Either nothing was pending, or this asks for something different. Either
        // way the wait starts from zero.
        if (pending is not null)
        {
            await _requestStore.DeleteAsync(pending.Id, cancellationToken).ConfigureAwait(false);
        }

        var now = _clock.TryGetNowUtc();

        var request = new PendingUnlockRequest(
            Guid.NewGuid(),
            proposed,
            baseVersion,
            fingerprint,
            now,
            ElapsedSeconds: 0,
            LastCreditedTrustedUtc: now);

        await _requestStore.SaveAsync(request, cancellationToken).ConfigureAwait(false);

        // With the remote store this opens, or replaces, the request on the server,
        // which starts its wait on the server's clock from this moment.
        await _authority.OpenedAsync(request, cancellationToken).ConfigureAwait(false);

        // A replacement is recorded as an edit rather than a fresh request. Counting
        // it as new would let tweaking one request twice look like three separate
        // urges, and inflate the reliance figure with what is really one.
        await RecordAsync(
                pending is null ? EnforcementInsightKinds.UnlockRequested : EnforcementInsightKinds.UnlockRequestEdited,
                cancellationToken)
            .ConfigureAwait(false);

        return new ProposalResult.Pending(classification, request);
    }

    public async Task<IReadOnlyList<PendingRequestView>> ListRequestsAsync(
        CancellationToken cancellationToken = default)
    {
        var requests = await _requestStore.ListAsync(cancellationToken).ConfigureAwait(false);
        if (requests.Count == 0) return [];

        var current = await _ruleStore.LoadAsync(cancellationToken).ConfigureAwait(false);

        var views = new List<PendingRequestView>(requests.Count);
        foreach (var request in requests)
        {
            var credited = await CreditAsync(request, cancellationToken).ConfigureAwait(false);
            views.Add(new PendingRequestView(
                credited,
                ChangeClassifier.Classify(current.Rules, credited.ProposedRules)));
        }

        return views;
    }

    public async Task<PendingRequestView?> GetRequestAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var request = await _requestStore.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (request is null) return null;

        var credited = await CreditAsync(request, cancellationToken).ConfigureAwait(false);
        var current = await _ruleStore.LoadAsync(cancellationToken).ConfigureAwait(false);

        return new PendingRequestView(
            credited,
            ChangeClassifier.Classify(current.Rules, credited.ProposedRules));
    }

    /// <summary>
    /// Applies every pending request whose wait has been served. Called every minute,
    /// so a change requested last night is in force at six this morning without
    /// anyone resubmitting it.
    /// </summary>
    /// <remarks>
    /// Opens no edit window, unlike a resubmitted served request. Applying one change
    /// automatically is the change that waited; opening a window on top would let
    /// anything else be loosened at once the next morning without waiting at all.
    ///
    /// A request whose base is no longer the current rules is left pending. Applying
    /// it over the newer rules would undo whatever was tightened since, which is a
    /// loosening nobody waited for.
    /// </remarks>
    public async Task<int> ApplyServedAsync(CancellationToken cancellationToken = default)
    {
        var applied = 0;

        foreach (var request in await _requestStore.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            var credited = await CreditAsync(request, cancellationToken).ConfigureAwait(false);
            if (!await _authority.IsServedAsync(credited, cancellationToken).ConfigureAwait(false)) continue;

            var current = await _ruleStore.LoadAsync(cancellationToken).ConfigureAwait(false);
            if (!string.Equals(current.Version, credited.BaseVersion, StringComparison.Ordinal)) continue;

            // Permanent stays permanent, whatever was waited for.
            var classification = ChangeClassifier.Classify(current.Rules, credited.ProposedRules);
            if (classification.IsForbidden) continue;

            var result = await ApplyAsync(credited.ProposedRules, credited.BaseVersion, classification, cancellationToken)
                .ConfigureAwait(false);
            if (result is not ProposalResult.Applied) continue;

            await _requestStore.DeleteAsync(credited.Id, cancellationToken).ConfigureAwait(false);
            await _authority.ConsumedAsync(credited, cancellationToken).ConfigureAwait(false);
            await RecordAsync(EnforcementInsightKinds.UnlockRequestCompleted, cancellationToken).ConfigureAwait(false);
            applied++;
        }

        return applied;
    }

    /// <summary>
    /// Credits every pending request. Called by the background ticker.
    /// </summary>
    public async Task CreditAllAsync(CancellationToken cancellationToken = default)
    {
        foreach (var request in await _requestStore.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            await CreditAsync(request, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Abandons a pending request.
    /// </summary>
    /// <remarks>
    /// Always immediate. Abandoning removes a future loosening, which is a
    /// tightening, and tightening never waits.
    /// </remarks>
    public async Task<bool> AbandonRequestAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var existing = await _requestStore.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (existing is null) return false;

        var removed = await _requestStore.DeleteAsync(id, cancellationToken).ConfigureAwait(false);

        // One of the more telling signals the scoreboard has: an urge that passed
        // on its own before the seven days were up.
        if (removed)
        {
            await _authority.AbandonedAsync(existing, cancellationToken).ConfigureAwait(false);
            await RecordAsync(EnforcementInsightKinds.UnlockRequestAbandoned, cancellationToken).ConfigureAwait(false);
        }

        return removed;
    }

    /// <summary>
    /// Records an event, or skips it when time is untrusted.
    /// </summary>
    /// <remarks>
    /// A gap in the record is visible. A timestamp borrowed from a clock the user
    /// controls looks like evidence and is not, so skipping is the honest option.
    /// </remarks>
    private async Task RecordAsync(string kind, CancellationToken cancellationToken)
    {
        if (_insight is null || _clock.TryGetNowUtc() is not { } now) return;

        await _insight.RecordAsync(
            new InsightEvent(
                Guid.NewGuid(),
                now,
                EnforcementInsightKinds.Category,
                kind,
                new Dictionary<string, string>()),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Advances a request's countdown by however much trusted time has passed.
    /// </summary>
    /// <remarks>
    /// Called both on read and by a background ticker. The ticker is what matters:
    /// crediting only when someone looks would mean a request that nobody opened
    /// for a week arrived at one enormous credit, which the single-credit cap would
    /// then clip. Frequent small credits are never clipped.
    /// </remarks>
    public Task<PendingUnlockRequest> CreditAsync(
        PendingUnlockRequest request,
        CancellationToken cancellationToken = default) =>
        _authority.RefreshAsync(request, cancellationToken);
}
