using FocusTool.Core.Rules;

namespace FocusTool.Core.Storage;

/// <summary>A stored rule set together with the version token needed to replace it.</summary>
/// <param name="SavedAtUtc">
/// When the revision was written, or null if trusted time was unavailable at the
/// moment of writing.
/// </param>
/// <remarks>
/// The timestamp is nullable rather than falling back to the system clock, which
/// would be a lie dressed as data. Tightening a rule is allowed even while time is
/// untrusted, because refusing to let someone restrict themselves harder would be
/// the wrong way to fail, so genuinely undated revisions can exist.
/// </remarks>
public sealed record RuleSetSnapshot(RuleSet Rules, string Version, DateTimeOffset? SavedAtUtc);

/// <summary>
/// Where the rules live.
/// </summary>
/// <remarks>
/// This interface exists so that moving state off the machine is a later feature
/// rather than a rewrite. Version one stores rules locally; the remote state
/// store implements this same contract without any caller changing.
///
/// Every method is asynchronous and every write carries a version token for that
/// reason: a local file needs neither, but a hosted backend needs both, and
/// retrofitting them later would reach into every call site.
/// </remarks>
public interface IRuleStore
{
    Task<RuleSetSnapshot> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the stored rules. <paramref name="expectedVersion"/> must match the
    /// version last loaded, so a concurrent write fails loudly instead of being
    /// silently overwritten.
    /// </summary>
    /// <exception cref="ConcurrentRuleModificationException">The stored version moved on.</exception>
    Task<RuleSetSnapshot> SaveAsync(
        RuleSet rules,
        string expectedVersion,
        CancellationToken cancellationToken = default);
}

public sealed class ConcurrentRuleModificationException : Exception
{
    public ConcurrentRuleModificationException(string expectedVersion, string actualVersion)
        : base($"Rules changed underneath this write. Expected version '{expectedVersion}', found '{actualVersion}'.")
    {
        ExpectedVersion = expectedVersion;
        ActualVersion = actualVersion;
    }

    public string ExpectedVersion { get; }

    public string ActualVersion { get; }
}
