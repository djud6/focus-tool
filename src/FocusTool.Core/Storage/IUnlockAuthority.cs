namespace FocusTool.Core.Storage;

/// <summary>
/// Whatever decides when a pending request's seven days have been served.
/// </summary>
/// <remarks>
/// There are two. The local authority measures the wait with the trusted clock on
/// this machine, and exists so the tool works before the remote store is deployed.
/// The remote authority asks a server, and exists because on a machine its owner
/// administers, a local countdown can be edited by the person it restrains.
///
/// The proposed rules themselves always stay local. The server only ever sees a
/// fingerprint, so it cannot tell what is blocked.
///
/// <b>The load-bearing rule:</b> <see cref="IsServedAsync"/> is a separate question
/// from <see cref="RefreshAsync"/>, and must never be answered from cached data.
/// The request record carries an elapsed figure for display. If that cached figure
/// said seven days while the server was unreachable, trusting it would apply a
/// change the server never confirmed, and quietly undo the entire reason the
/// remote store exists.
/// </remarks>
public interface IUnlockAuthority
{
    /// <summary>A new request was created, or replaced a different one.</summary>
    Task OpenedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Brings the request's displayed countdown up to date.
    /// </summary>
    /// <remarks>
    /// For display only. A null <see cref="PendingUnlockRequest.LastCreditedTrustedUtc"/>
    /// on the result means the countdown is currently paused, for example because
    /// trusted time or the server is unavailable.
    /// </remarks>
    Task<PendingUnlockRequest> RefreshAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// True only when the wait for exactly this proposal has been served, confirmed
    /// freshly. Any doubt, including an unreachable authority, answers false.
    /// </summary>
    Task<bool> IsServedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default);

    /// <summary>A served request was applied and is now spent.</summary>
    Task ConsumedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default);

    /// <summary>A pending request was abandoned before being served.</summary>
    Task AbandonedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default);
}
