namespace FocusTool.Core.Storage;

/// <summary>
/// A pending uninstall request and its wait, as stored.
/// </summary>
/// <remarks>
/// Durations are ticks rather than a timer type so this project stays free of the
/// time module. The service turns these into a timer and back.
/// </remarks>
public sealed record UninstallRecord(
    Guid Id,
    DateTimeOffset? RequestedAtTrustedUtc,
    long ElapsedTicks,
    long LastMonotonicTicks,
    DateTimeOffset? LastTrustedUtc,
    long ElapsedTicksAtLastTrusted);

/// <summary>At most one uninstall request at a time.</summary>
public interface IUninstallStore
{
    Task<UninstallRecord?> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(UninstallRecord record, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
