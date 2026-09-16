using System.Security.Cryptography;
using System.Text;
using FocusTool.Core.Storage;

namespace FocusTool.Enforcement;

/// <summary>
/// Hashes and checks the commitment code.
/// </summary>
/// <remarks>
/// <b>Understand what this is for, because it is not what it looks like.</b>
///
/// The code is typed blind, unseen, and never written down. It is therefore
/// unrecoverable by design, and that is the point: the code is not the way out.
/// Time is. The code exists only to stop casual in-app editing, the way a lid
/// stops you knocking a drink over rather than stopping someone drinking it.
///
/// So the realistic attacker here is not someone guessing the code. It is the
/// owner, who could replace the stored hash with one they know. The defences
/// below are still worth having, but the thing that actually makes the wait mean
/// something is keeping the countdown off this machine.
///
/// The brief sets explicit criteria, and each is met deliberately:
/// the code is never stored or logged in any recoverable form; comparison is
/// constant time; and a failed attempt reveals nothing about how close it was,
/// including whether a code is set at all.
/// </remarks>
public static class CommitmentLock
{
    /// <summary>
    /// Deliberately slow. The code is random and never the intended unlock path,
    /// so this is belt and braces rather than the main defence.
    /// </summary>
    public const int Iterations = 600_000;

    private const int SaltBytes = 32;
    private const int HashBytes = 32;

    /// <summary>
    /// Minimum length. Enough that a code typed blind on a keyboard is not
    /// trivially enumerable, without being so long that typing it blind fails.
    /// </summary>
    public const int MinimumCodeLength = 8;

    /// <summary>
    /// Derives the stored form of a code.
    /// </summary>
    /// <remarks>
    /// The caller is expected to clear its copy of <paramref name="code"/>
    /// afterwards. Note honestly that a .NET string cannot be reliably wiped, and
    /// neither can one in the browser layer above it, so the real mitigation is
    /// keeping its lifetime short rather than pretending it is erased.
    /// </remarks>
    public static LockState Derive(string code, DateTimeOffset? editWindowClosesAtTrustedUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        if (code.Length < MinimumCodeLength)
        {
            throw new ArgumentException(
                $"A commitment code must be at least {MinimumCodeLength} characters.",
                nameof(code));
        }

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Hash(code, salt, Iterations);

        return new LockState(hash, salt, Iterations, editWindowClosesAtTrustedUtc);
    }

    /// <summary>
    /// Checks a submitted code.
    /// </summary>
    /// <remarks>
    /// Returns false when no code is set, rather than true or an error. Any other
    /// answer would tell a caller whether a code exists, which is itself
    /// information the brief says must not leak.
    ///
    /// The work is done even when there is nothing to compare against, so that the
    /// time taken does not differ between "no code set" and "wrong code".
    /// </remarks>
    public static bool Verify(string? code, LockState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        // A fixed decoy, so the unset case costs the same as the set one.
        var salt = state.Salt ?? new byte[SaltBytes];
        var expected = state.Hash ?? new byte[HashBytes];
        var iterations = state.Iterations > 0 ? state.Iterations : Iterations;

        var candidate = Hash(code ?? string.Empty, salt, iterations);

        var matches = CryptographicOperations.FixedTimeEquals(candidate, expected);

        // The comparison still runs before this, so the timing is unchanged.
        return matches && state.CodeIsSet;
    }

    private static byte[] Hash(string code, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(code),
            salt,
            iterations,
            HashAlgorithmName.SHA512,
            HashBytes);
}
