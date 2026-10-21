namespace FocusTool.Core.Storage;

/// <summary>A rule change's wait until the next morning, as stored.</summary>
/// <param name="EffectiveAtLocal">06:00 on the date after the request, local wall-clock time.</param>
/// <param name="Timer">The machine's own timer since the request, so the clock alone cannot serve it.</param>
public sealed record UnlockWaitRecord(Guid RequestId, DateTime EffectiveAtLocal, WaitTimerRecord Timer);

/// <summary>One wait per pending request, owned by the authority that measures it.</summary>
public interface IUnlockWaitStore
{
    Task<UnlockWaitRecord?> LoadAsync(Guid requestId, CancellationToken cancellationToken = default);

    Task SaveAsync(UnlockWaitRecord record, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid requestId, CancellationToken cancellationToken = default);
}
