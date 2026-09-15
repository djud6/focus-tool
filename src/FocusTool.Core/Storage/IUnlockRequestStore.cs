using FocusTool.Core.Rules;

namespace FocusTool.Core.Storage;

/// <summary>
/// A change that permits something new, waiting out its seven days.
/// </summary>
/// <param name="ProposalFingerprint">
/// Identifies what is being asked for. Re-submitting the same proposal is not an
/// edit and must not restart the wait; submitting a different one is and must.
/// </param>
/// <param name="ElapsedSeconds">
/// Credited time, accumulated rather than derived from a deadline. Stored as
/// seconds so the record carries no dependency on the time module.
/// </param>
/// <param name="RequestedAtTrustedUtc">
/// Null when the request was opened while time was untrusted, which is possible
/// because opening a request is not itself a loosening.
/// </param>
public sealed record PendingUnlockRequest(
    Guid Id,
    RuleSet ProposedRules,
    string BaseVersion,
    string ProposalFingerprint,
    DateTimeOffset? RequestedAtTrustedUtc,
    long ElapsedSeconds,
    DateTimeOffset? LastCreditedTrustedUtc);

/// <summary>
/// Where pending requests live.
/// </summary>
/// <remarks>
/// This is the interface that matters most for the hosted store. The rule set
/// itself being local is survivable, because rewriting it is a visible act with a
/// history. The countdown being local is not, because a countdown is only worth
/// anything if the passage of time cannot be faked, and locally it can.
/// </remarks>
public interface IUnlockRequestStore
{
    Task<IReadOnlyList<PendingUnlockRequest>> ListAsync(CancellationToken cancellationToken = default);

    Task<PendingUnlockRequest?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task SaveAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default);

    /// <summary>Returns false when there was nothing to remove.</summary>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
