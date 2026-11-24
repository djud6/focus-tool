using System.Collections;
using System.Collections.Immutable;

namespace FocusTool.Core.Rules;

/// <summary>
/// An immutable collection of rules, addressed by target rather than by rule id.
/// </summary>
/// <remarks>
/// Several rules may share a target. When they do, the target's permitted time is
/// the intersection of what each rule permits, so adding a second rule to a
/// target can only ever narrow it. That property is what lets change
/// classification treat "add a rule" as unconditionally safe.
/// </remarks>
public sealed class RuleSet : IReadOnlyCollection<Rule>
{
    public static readonly RuleSet Empty = new(ImmutableArray<Rule>.Empty);

    private readonly ImmutableArray<Rule> _rules;
    private readonly ImmutableDictionary<TargetKey, ImmutableArray<Rule>> _byTarget;

    public RuleSet(IEnumerable<Rule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        _rules = rules.ToImmutableArray();

        var duplicateId = _rules
            .GroupBy(r => r.Id, StringComparer.Ordinal)
            .FirstOrDefault(g => g.Count() > 1);

        if (duplicateId is not null)
        {
            throw new ArgumentException($"Duplicate rule id '{duplicateId.Key}'.", nameof(rules));
        }

        _byTarget = _rules
            .GroupBy(r => r.Target)
            .ToImmutableDictionary(g => g.Key, g => g.ToImmutableArray());
    }

    public int Count => _rules.Length;

    public ImmutableArray<Rule> Rules => _rules;

    public IEnumerable<TargetKey> Targets => _byTarget.Keys;

    public ImmutableArray<Rule> ForTarget(TargetKey target) =>
        _byTarget.TryGetValue(target, out var rules) ? rules : ImmutableArray<Rule>.Empty;

    /// <summary>
    /// The weekly minutes this rule set permits for a target. A target with no
    /// rules is unrestricted, which is why the default is a full mask rather than
    /// an empty one.
    /// </summary>
    public WeeklyMask PermittedMask(TargetKey target)
    {
        var rules = ForTarget(target);
        if (rules.IsEmpty) return WeeklyMask.Full();

        var mask = rules[0].PermittedMask();
        for (var i = 1; i < rules.Length; i++)
        {
            mask = mask.Intersect(rules[i].PermittedMask());
        }

        return mask;
    }

    /// <summary>
    /// The tightest daily budget applying to a target, or null when unbudgeted.
    /// Reserved alongside <see cref="Rule.BudgetMinutes"/>.
    /// </summary>
    public int? BudgetMinutes(TargetKey target)
    {
        var budgets = ForTarget(target)
            .Select(r => r.BudgetMinutes)
            .Where(b => b is not null)
            .Select(b => b!.Value)
            .ToArray();

        return budgets.Length == 0 ? null : budgets.Min();
    }

    /// <summary>
    /// Whether safe search applies to a target. Any rule enabling it wins, since
    /// that is the stricter reading and a second rule must only ever narrow.
    /// </summary>
    public bool SafeSearchEnabled(TargetKey target) => ForTarget(target).Any(r => r.SafeSearch);

    /// <summary>Whether YouTube is tamed for a target. Any rule asking wins, as with safe search.</summary>
    public bool TameYouTubeEnabled(TargetKey target) => ForTarget(target).Any(r => r.TameYouTube);

    /// <summary>
    /// The YouTube channels kept open while a target is blocked. Only channels every
    /// rule on the target names, so that, like time, a second rule can only narrow.
    /// </summary>
    public ImmutableArray<string> YouTubeChannels(TargetKey target)
    {
        var rules = ForTarget(target);
        if (rules.IsEmpty) return [];

        IEnumerable<string> channels = rules[0].YouTubeChannels;
        for (var i = 1; i < rules.Length; i++)
        {
            channels = channels.Intersect(rules[i].YouTubeChannels, StringComparer.Ordinal);
        }

        return [.. channels];
    }

    /// <summary>The strictest tier applying to a target, or null when the target is unrestricted.</summary>
    public RuleTier? StrictestTier(TargetKey target)
    {
        var rules = ForTarget(target);
        return rules.IsEmpty ? null : rules.Max(r => r.Tier);
    }

    public RuleSet With(Rule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return new RuleSet(_rules.Add(rule));
    }

    public RuleSet Without(string ruleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);
        return new RuleSet(_rules.Where(r => !string.Equals(r.Id, ruleId, StringComparison.Ordinal)));
    }

    public IEnumerator<Rule> GetEnumerator() => ((IEnumerable<Rule>)_rules).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
