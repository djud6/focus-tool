using System.Collections.Immutable;
using FocusTool.Core.Rules;

namespace FocusTool.Core.Breaks;

/// <summary>
/// How long a break lasts, and how long asking for one waits.
/// </summary>
/// <remarks>
/// The wait grows with how many unplanned breaks were taken in the last seven days,
/// so an occasional break is cheap and a habit of them slows itself down without
/// anyone having to notice the pattern first. See planning-brief-v3.md.
/// </remarks>
public sealed record BreakSettings
{
    public const int MinLengthMinutes = 5;
    public const int MaxLengthMinutes = 240;
    public const int MaxWaitMinutes = 1440;
    public const int MaxWaitEntries = 20;

    public static BreakSettings Default { get; } = new(30, [0, 10, 30, 40, 60, 120, 120, 120, null]);

    public BreakSettings(int lengthMinutes, ImmutableArray<int?> waitMinutes)
    {
        LengthMinutes = lengthMinutes;
        WaitMinutes = waitMinutes.IsDefault ? [] : waitMinutes;
    }

    public int LengthMinutes { get; }

    /// <summary>
    /// The wait, indexed by breaks already taken. The last entry covers every count
    /// beyond the list. Null means the next morning.
    /// </summary>
    public ImmutableArray<int?> WaitMinutes { get; }

    /// <summary>Why these settings are not allowed, or null when they are.</summary>
    public string? Problem()
    {
        if (LengthMinutes is < MinLengthMinutes or > MaxLengthMinutes)
        {
            return $"A break lasts between {MinLengthMinutes} and {MaxLengthMinutes} minutes.";
        }

        if (WaitMinutes.Length is 0 or > MaxWaitEntries)
        {
            return $"The wait table has between 1 and {MaxWaitEntries} entries.";
        }

        if (WaitMinutes.Any(w => w is < 0 or > MaxWaitMinutes))
        {
            return $"Each wait is between 0 and {MaxWaitMinutes} minutes, or the next morning.";
        }

        return null;
    }

    /// <summary>The wait after <paramref name="taken"/> breaks. Null means the next morning.</summary>
    public int? WaitFor(int taken)
    {
        if (WaitMinutes.IsEmpty) return null;
        return WaitMinutes[Math.Clamp(taken, 0, WaitMinutes.Length - 1)];
    }

    /// <summary>
    /// True when these settings allow nothing <paramref name="current"/> does not: no
    /// longer a break, and no shorter a wait at any count. Such a change applies at
    /// once; anything else is a loosening and waits until the next morning.
    /// </summary>
    public bool IsNoLooserThan(BreakSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);

        if (LengthMinutes > current.LengthMinutes) return false;

        // Compare far enough that both tables have reached their last entry, which
        // then holds for every count beyond.
        var span = Math.Max(WaitMinutes.Length, current.WaitMinutes.Length);
        for (var taken = 0; taken < span; taken++)
        {
            if (Minutes(WaitFor(taken)) < Minutes(current.WaitFor(taken))) return false;
        }

        return true;
    }

    // The next morning is longer than any wait in minutes.
    private static long Minutes(int? wait) => wait ?? long.MaxValue;

    public bool Equals(BreakSettings? other) =>
        other is not null
        && LengthMinutes == other.LengthMinutes
        && WaitMinutes.SequenceEqual(other.WaitMinutes);

    public override int GetHashCode() => HashCode.Combine(LengthMinutes, WaitMinutes.Length);
}

/// <summary>When a loosening applies: the next morning.</summary>
public static class NextMorning
{
    /// <summary>The hour a loosening lands.</summary>
    public static readonly TimeOnly Hour = new(6, 0);

    /// <summary>
    /// Time that must also pass on the machine's own timer, so moving the clock
    /// forward to tomorrow morning does not finish the wait. Six hours is the least
    /// "06:00 tomorrow" can be, from a request just before midnight.
    /// </summary>
    public static readonly TimeSpan AtLeast = TimeSpan.FromHours(6);

    /// <summary>
    /// 06:00 on tomorrow's date. A request at 05:50 lands tomorrow, not in ten
    /// minutes, and one at 23:00 lands in seven hours, not thirty-one.
    /// </summary>
    public static DateTime After(DateTime localNow) => localNow.Date.AddDays(1) + Hour.ToTimeSpan();
}

/// <summary>What a break does to the rules.</summary>
public static class BreakEffect
{
    /// <summary>
    /// The rules in force during a break: the permanent tier, and nothing else.
    /// </summary>
    /// <remarks>
    /// Applied to the rules before the plan is computed, at every place a plan is
    /// computed, so the browser policy, the extension and the desktop app all see
    /// the same lifted set and the permanent tier is untouched by construction.
    /// </remarks>
    public static RuleSet Lift(RuleSet rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return new RuleSet(rules.Rules.Where(r => r.Tier == RuleTier.Permanent));
    }
}
