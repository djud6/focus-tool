using System.Text.Json;
using System.Text.Json.Serialization;
using FocusTool.Core.Rules;

namespace FocusTool.Enforcement.Storage;

/// <summary>
/// The on-disk shape of a rule.
/// </summary>
/// <remarks>
/// Deliberately separate from the domain type rather than serialising
/// <see cref="Rule"/> directly.
///
/// Two reasons. The domain constructor validates, and a stored revision that was
/// legal when written must still load even if the rules change later; hitting a
/// validating constructor during a read turns old data into a crash. And the
/// on-disk format must not shift because someone renamed a property, which is
/// exactly what direct serialisation invites.
///
/// Enums are stored as names rather than numbers for the same reason. Reordering
/// an enum would silently reinterpret every stored rule.
/// </remarks>
internal sealed record RuleDto
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public required string Pattern { get; init; }
    public required string Tier { get; init; }
    public TimeWindowDto[] Windows { get; init; } = [];
    public int? BudgetMinutes { get; init; }
    public bool SafeSearch { get; init; }
    public bool TameYouTube { get; init; }
    public string[] YouTubeChannels { get; init; } = [];
    public DateTimeOffset CreatedAtUtc { get; init; }

    public static RuleDto From(Rule rule) => new()
    {
        Id = rule.Id,
        Kind = rule.Kind.ToString(),
        Pattern = rule.Pattern,
        Tier = rule.Tier.ToString(),
        Windows = rule.Windows.Select(TimeWindowDto.From).ToArray(),
        BudgetMinutes = rule.BudgetMinutes,
        SafeSearch = rule.SafeSearch,
        TameYouTube = rule.TameYouTube,
        YouTubeChannels = [.. rule.YouTubeChannels],
        CreatedAtUtc = rule.CreatedAtUtc
    };

    public Rule ToRule() => new(
        Id,
        Enum.Parse<RuleKind>(Kind, ignoreCase: true),
        Pattern,
        Enum.Parse<RuleTier>(Tier, ignoreCase: true),
        Windows.Select(w => w.ToWindow()),
        BudgetMinutes,
        SafeSearch,
        CreatedAtUtc,
        TameYouTube,
        YouTubeChannels);
}

internal sealed record TimeWindowDto
{
    public required string Day { get; init; }
    public required string Start { get; init; }
    public required string End { get; init; }

    public static TimeWindowDto From(TimeWindow window) => new()
    {
        Day = window.Day.ToString(),
        Start = window.Start.ToString("HH\\:mm"),
        End = window.End.ToString("HH\\:mm")
    };

    public TimeWindow ToWindow() => new(
        Enum.Parse<DayOfWeek>(Day, ignoreCase: true),
        TimeOnly.ParseExact(Start, "HH\\:mm"),
        TimeOnly.ParseExact(End, "HH\\:mm"));
}

internal static class RuleSerialization
{
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Written to a file a person may need to read while diagnosing a problem
        // they cannot undo for seven days. Legibility is worth the bytes.
        WriteIndented = true
    };

    public static string Serialize(RuleSet rules) =>
        JsonSerializer.Serialize(rules.Rules.Select(RuleDto.From).ToArray(), Options);

    public static RuleSet Deserialize(string json)
    {
        var dtos = JsonSerializer.Deserialize<RuleDto[]>(json, Options)
            ?? throw new InvalidDataException("Stored rule set was null.");

        return new RuleSet(dtos.Select(d => d.ToRule()));
    }
}
