using System.Collections.Immutable;

namespace FocusTool.Core.Rules;

public enum RuleKind
{
    /// <summary>A URL pattern, matched by the browser extension.</summary>
    Website = 0,

    /// <summary>An executable or process name, matched by app enforcement.</summary>
    Application = 1
}

/// <summary>
/// How strictly a target is restricted. Ordered by strictness, so a larger value
/// is always stricter. Moving up is a tightening, moving down is a loosening.
/// </summary>
public enum RuleTier
{
    /// <summary>Permitted only inside the rule's windows.</summary>
    Scheduled = 0,

    /// <summary>Never permitted. Removable through the seven-day request cycle.</summary>
    Blocked = 1,

    /// <summary>
    /// Never permitted, and there is no removal path at all. Seeded by the system
    /// for the adult content category only. Deliberately not user-assignable, so
    /// that nothing can be made irreversible in the heat of the moment.
    /// </summary>
    Permanent = 2
}

/// <summary>
/// One restriction on one target.
/// </summary>
public sealed record Rule
{
    public Rule(
        string id,
        RuleKind kind,
        string pattern,
        RuleTier tier,
        IEnumerable<TimeWindow>? windows = null,
        int? budgetMinutes = null,
        DateTimeOffset? createdAtUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);

        var windowList = windows?.ToImmutableArray() ?? ImmutableArray<TimeWindow>.Empty;

        if (tier == RuleTier.Scheduled && windowList.IsEmpty)
        {
            throw new ArgumentException(
                "A Scheduled rule must define at least one window. A rule permitting nothing is Blocked.",
                nameof(windows));
        }

        if (tier != RuleTier.Scheduled && !windowList.IsEmpty)
        {
            throw new ArgumentException(
                $"A {tier} rule permits nothing, so it cannot carry windows.",
                nameof(windows));
        }

        // Enforced at the type level because the brief makes it a hard constraint:
        // a budget with no schedule is one click away all morning until it runs
        // out, which is the exact interleaving failure budgets are meant to avoid.
        if (budgetMinutes is not null && tier != RuleTier.Scheduled)
        {
            throw new ArgumentException(
                "A budget may only constrain a Scheduled rule. A budget without a schedule can open " +
                "time that no window permitted, which is a loosening disguised as a limit.",
                nameof(budgetMinutes));
        }

        if (budgetMinutes is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(budgetMinutes),
                budgetMinutes,
                "A budget must be positive. Use a tier of Blocked to permit nothing.");
        }

        Id = id;
        Kind = kind;
        // Normalised so that target identity is case-insensitive. Domains and
        // executable names are both case-insensitive in practice, and without
        // this "YouTube.com" and "youtube.com" would compare as separate targets,
        // which would let a case change read as a removal plus an addition.
        Pattern = pattern.Trim().ToLowerInvariant();
        Tier = tier;
        Windows = windowList;
        BudgetMinutes = budgetMinutes;
        CreatedAtUtc = createdAtUtc ?? DateTimeOffset.UnixEpoch;
    }

    public string Id { get; }

    public RuleKind Kind { get; }

    /// <summary>URL pattern or process name. Matching itself belongs to the enforcement modules.</summary>
    public string Pattern { get; }

    public RuleTier Tier { get; }

    /// <summary>Empty unless <see cref="Tier"/> is <see cref="RuleTier.Scheduled"/>.</summary>
    public ImmutableArray<TimeWindow> Windows { get; }

    /// <summary>
    /// Reserved. Daily permitted minutes inside the schedule. Deferred from
    /// version one by decision; the field exists so that adding budgets later is
    /// a feature rather than a rewrite. Null means no budget.
    /// </summary>
    public int? BudgetMinutes { get; }

    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// The set of weekly minutes this rule permits. Blocked and Permanent permit
    /// nothing; Scheduled permits the union of its windows.
    /// </summary>
    public WeeklyMask PermittedMask() =>
        Tier == RuleTier.Scheduled
            ? WeeklyMask.FromWindows(Windows)
            : WeeklyMask.Empty();

    /// <summary>The identity used when comparing two rule sets: kind plus pattern, not <see cref="Id"/>.</summary>
    public TargetKey Target => new(Kind, Pattern);
}

/// <summary>
/// Identifies what a rule restricts. Change classification compares targets
/// rather than rule ids, so that deleting a rule and adding a stricter
/// replacement is correctly seen as a tightening instead of a removal.
/// </summary>
public readonly record struct TargetKey(RuleKind Kind, string Pattern)
{
    public override string ToString() => $"{Kind}:{Pattern}";
}
