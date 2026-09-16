namespace FocusTool.Core.Storage;

/// <summary>
/// The stored form of the commitment code, and whether editing is currently open.
/// </summary>
/// <param name="Hash">
/// A one-way derivation of the code. The code itself is never stored anywhere, in
/// any form, and cannot be recovered from this.
/// </param>
/// <param name="EditWindowClosesAtTrustedUtc">
/// When the current edit window ends, or null when no window is open.
/// </param>
public sealed record LockState(
    byte[]? Hash,
    byte[]? Salt,
    int Iterations,
    DateTimeOffset? EditWindowClosesAtTrustedUtc)
{
    public static LockState Unset { get; } = new(null, null, 0, null);

    public bool CodeIsSet => Hash is { Length: > 0 } && Salt is { Length: > 0 };
}

public interface ILockStore
{
    Task<LockState> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(LockState state, CancellationToken cancellationToken = default);
}
