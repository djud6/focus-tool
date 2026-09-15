using FocusTool.Core.Rules;
using FocusTool.Core.Storage;

namespace FocusTool.Enforcement;

/// <summary>
/// Installs the permanent tier.
/// </summary>
/// <remarks>
/// This exists because of a deliberate gap. The permanent tier is not
/// user-assignable: the change classifier refuses any proposal that creates one,
/// so that nothing can be made irreversible in a bad moment. That refusal is
/// absolute, which means the adult category cannot arrive through the normal path
/// either. It has to be seeded by the system.
///
/// So this class writes straight to the rule store rather than going through the
/// proposal facade. That is the whole point, and it is why this is not exposed
/// through the API and why it only ever adds.
///
/// <b>It can only add.</b> Seeding never removes or weakens an existing rule, so
/// running it again after an update installs new entries and cannot undo the
/// tier. A shrinking blocklist upstream must not become an unblocking here.
/// </remarks>
public static class PermanentRuleSeeder
{
    /// <summary>
    /// The starting set.
    /// </summary>
    /// <remarks>
    /// A placeholder for the maintained blocklist that browser enforcement will
    /// ingest and refresh. X is here as a whole site by decision: it exposes no
    /// reliable in-page adult marker, its adult content arrives through the
    /// algorithmic feed and search, and the sensitive-media setting is
    /// account-level and trivially flipped, so partial filtering is not achievable.
    /// </remarks>
    public static IReadOnlyList<string> BuiltInPatterns { get; } =
    [
        "x.com",
        "twitter.com"
    ];

    public static async Task<int> SeedAsync(
        IRuleStore store,
        IEnumerable<string>? patterns = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(store);

        var wanted = (patterns ?? BuiltInPatterns)
            .Select(p => p.Trim().ToLowerInvariant())
            .Where(p => p.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (wanted.Length == 0) return 0;

        var snapshot = await store.LoadAsync(cancellationToken).ConfigureAwait(false);

        var missing = wanted
            .Where(pattern => !snapshot.Rules
                .ForTarget(new TargetKey(RuleKind.Website, pattern))
                .Any(r => r.Tier == RuleTier.Permanent))
            .ToArray();

        if (missing.Length == 0) return 0;

        var added = missing.Select(pattern => new Rule(
            $"permanent:{pattern}",
            RuleKind.Website,
            pattern,
            RuleTier.Permanent));

        var updated = new RuleSet(snapshot.Rules.Rules.Concat(added));

        await store.SaveAsync(updated, snapshot.Version, cancellationToken).ConfigureAwait(false);

        return missing.Length;
    }
}
