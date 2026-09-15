using System.Collections;

namespace FocusTool.Core.Rules;

/// <summary>
/// The set of minutes in a week during which something is permitted.
/// </summary>
/// <remarks>
/// This type exists to make the tightening asymmetry decidable rather than
/// guessable. Comparing schedules by their start and end times is wrong: moving
/// a window from 18:00-22:00 to 19:00-23:00 is neither shorter nor longer, it is
/// a shift that opens an hour which was previously closed, and that is a
/// loosening. Representing a schedule as the set of minutes it permits reduces
/// the question to subset containment, which is exact.
///
/// A week is modelled as 7 * 1440 = 10080 discrete minutes. Sunday is index 0,
/// matching <see cref="DayOfWeek"/>. These are local wall-clock minutes; see the
/// planning brief on why schedules are wall-clock while waits are UTC.
/// </remarks>
public sealed class WeeklyMask : IEquatable<WeeklyMask>
{
    public const int MinutesPerDay = 1440;
    public const int DaysPerWeek = 7;
    public const int MinutesPerWeek = MinutesPerDay * DaysPerWeek;

    private readonly BitArray _bits;

    private WeeklyMask(BitArray bits) => _bits = bits;

    /// <summary>Every minute of the week is permitted. This is what "no rule exists" means.</summary>
    public static WeeklyMask Full() => new(new BitArray(MinutesPerWeek, true));

    /// <summary>No minute of the week is permitted. This is what Blocked and Permanent mean.</summary>
    public static WeeklyMask Empty() => new(new BitArray(MinutesPerWeek, false));

    public bool IsEmpty => !_bits.HasAnySet();

    public bool IsFull
    {
        get
        {
            for (var i = 0; i < MinutesPerWeek; i++)
            {
                if (!_bits[i]) return false;
            }

            return true;
        }
    }

    /// <summary>Count of permitted minutes. Used for reporting, never for comparison.</summary>
    public int PermittedMinutes
    {
        get
        {
            var count = 0;
            for (var i = 0; i < MinutesPerWeek; i++)
            {
                if (_bits[i]) count++;
            }

            return count;
        }
    }

    public bool IsPermitted(DayOfWeek day, TimeOnly time) => _bits[IndexOf(day, time)];

    public bool IsPermitted(DateTime localTime) =>
        IsPermitted(localTime.DayOfWeek, TimeOnly.FromDateTime(localTime));

    /// <summary>
    /// True when every minute this mask permits is also permitted by <paramref name="other"/>.
    /// A proposed change is a tightening exactly when its mask is a subset of the current one.
    /// </summary>
    public bool IsSubsetOf(WeeklyMask other)
    {
        ArgumentNullException.ThrowIfNull(other);

        for (var i = 0; i < MinutesPerWeek; i++)
        {
            if (_bits[i] && !other._bits[i]) return false;
        }

        return true;
    }

    /// <summary>
    /// How many minutes this mask permits that <paramref name="other"/> does not.
    /// Zero means this mask is a subset of the other. Used to describe the size
    /// of a change, never to decide its direction.
    /// </summary>
    public int MinutesNotIn(WeeklyMask other)
    {
        ArgumentNullException.ThrowIfNull(other);

        var count = 0;
        for (var i = 0; i < MinutesPerWeek; i++)
        {
            if (_bits[i] && !other._bits[i]) count++;
        }

        return count;
    }

    public WeeklyMask Intersect(WeeklyMask other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new WeeklyMask(new BitArray(_bits).And(other._bits));
    }

    public WeeklyMask Union(WeeklyMask other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new WeeklyMask(new BitArray(_bits).Or(other._bits));
    }

    /// <summary>
    /// Builds the mask permitted by a set of windows. Windows are unioned, so
    /// overlapping windows behave sensibly rather than cancelling out.
    /// </summary>
    public static WeeklyMask FromWindows(IEnumerable<TimeWindow> windows)
    {
        ArgumentNullException.ThrowIfNull(windows);

        var bits = new BitArray(MinutesPerWeek, false);
        foreach (var window in windows)
        {
            foreach (var index in window.MinuteIndices())
            {
                bits[index] = true;
            }
        }

        return new WeeklyMask(bits);
    }

    internal static int IndexOf(DayOfWeek day, TimeOnly time) =>
        ((int)day * MinutesPerDay) + (time.Hour * 60) + time.Minute;

    public bool Equals(WeeklyMask? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;

        for (var i = 0; i < MinutesPerWeek; i++)
        {
            if (_bits[i] != other._bits[i]) return false;
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as WeeklyMask);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        for (var i = 0; i < MinutesPerWeek; i++)
        {
            hash.Add(_bits[i]);
        }

        return hash.ToHashCode();
    }
}

internal static class BitArrayExtensions
{
    public static bool HasAnySet(this BitArray bits)
    {
        for (var i = 0; i < bits.Length; i++)
        {
            if (bits[i]) return true;
        }

        return false;
    }
}
