using System.Collections.Immutable;
using FocusTool.Core.Rules;
using FocusTool.Core.Storage;

namespace FocusTool.Api.Enforcement;

/// <summary>Translates between the published wire shapes and the domain types.</summary>
public static class ApiMapping
{
    public static ApiRule ToApi(this Rule rule) => new(
        rule.Id,
        Lower(rule.Kind.ToString()),
        rule.Pattern,
        Lower(rule.Tier.ToString()),
        rule.Windows.Select(ToApi).ToArray(),
        rule.SafeSearch,
        rule.BudgetMinutes,
        rule.CreatedAtUtc,
        rule.TameYouTube,
        [.. rule.YouTubeChannels]);

    public static ApiTimeWindow ToApi(TimeWindow window) => new(
        Lower(window.Day.ToString()),
        window.Start.ToString("HH\\:mm"),
        window.End.ToString("HH\\:mm"));

    public static ApiRuleSetSnapshot ToApi(this RuleSetSnapshot snapshot) => new(
        snapshot.Rules.Rules.Select(ToApi).ToArray(),
        snapshot.Version,
        snapshot.SavedAtUtc);

    /// <param name="localNow">
    /// Now, local wall-clock time, to say when a change that waits would apply if
    /// submitted now. Omitted where the answer is not wanted.
    /// </param>
    public static ApiChangeClassification ToApi(this ChangeClassification classification, DateTime? localNow = null) => new(
        Lower(classification.Outcome.ToString()),
        classification.AppliesImmediately,
        classification.RequiresWait,
        // Deprecated by brief v3: waits are until the next morning, not a count of days.
        WaitDays: null,
        classification.RequiresWait && localNow is { } now
            ? BreakEndpoints.Local(Core.Breaks.NextMorning.After(now))
            : null,
        classification.Reasons.Select(ToApi).ToArray());

    public static ApiChangeReason ToApi(ChangeReason reason) => new(
        Camel(reason.Kind.ToString()),
        reason.Target.ToString(),
        reason.Description,
        Lower(reason.Severity.ToString()));

    /// <summary>
    /// Builds a domain rule set from a proposal.
    /// </summary>
    /// <remarks>
    /// Validation happens in the domain constructor, which throws on anything the
    /// model forbids, such as a budget with no schedule. Those throws are turned
    /// into a bad request rather than being pre-empted here, so there is exactly
    /// one place that decides what a legal rule is.
    /// </remarks>
    public static RuleSet ToDomain(this ApiRuleSetProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        return new RuleSet(proposal.Rules.Select(ToDomain));
    }

    public static Rule ToDomain(ApiRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        return new Rule(
            rule.Id,
            ParseEnum<RuleKind>(rule.Kind, nameof(rule.Kind)),
            rule.Pattern,
            ParseEnum<RuleTier>(rule.Tier, nameof(rule.Tier)),
            (rule.Windows ?? []).Select(ToDomain),
            rule.BudgetMinutes,
            rule.SafeSearch,
            rule.CreatedAtUtc,
            rule.TameYouTube,
            rule.YouTubeChannels);
    }

    public static TimeWindow ToDomain(ApiTimeWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);

        return new TimeWindow(
            ParseEnum<DayOfWeek>(window.Day, nameof(window.Day)),
            ParseTime(window.Start, nameof(window.Start)),
            ParseTime(window.End, nameof(window.End)));
    }

    public static ApiRule[] ToApi(this ImmutableArray<Rule> rules) => rules.Select(ToApi).ToArray();

    private static TEnum ParseEnum<TEnum>(string value, string field) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed)
            ? parsed
            : throw new ArgumentException(
                $"'{value}' is not a valid {field}. Expected one of: {string.Join(", ", Enum.GetNames<TEnum>().Select(Lower))}.",
                field);

    private static TimeOnly ParseTime(string value, string field) =>
        TimeOnly.TryParseExact(value, "HH\\:mm", out var parsed)
            ? parsed
            : throw new ArgumentException($"'{value}' is not a valid {field}. Expected 24-hour HH:mm.", field);

    private static string Lower(string value) => value.ToLowerInvariant();

    private static string Camel(string value) =>
        value.Length == 0 ? value : char.ToLowerInvariant(value[0]) + value[1..];
}
