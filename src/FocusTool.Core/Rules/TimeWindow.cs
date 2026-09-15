namespace FocusTool.Core.Rules;

/// <summary>
/// A single recurring window of permitted local wall-clock time, such as
/// "Wednesday 18:00 to 22:00".
/// </summary>
/// <remarks>
/// <see cref="End"/> is exclusive. A window whose end is at or before its start
/// wraps past midnight into the following day, so 22:00 to 02:00 is four hours
/// spanning two calendar days rather than an error.
/// </remarks>
public sealed record TimeWindow
{
    public TimeWindow(DayOfWeek day, TimeOnly start, TimeOnly end)
    {
        if (start == end)
        {
            throw new ArgumentException(
                "A window's start and end must differ. Use a rule tier of Blocked to permit nothing, " +
                "and a full-week schedule to permit everything.",
                nameof(end));
        }

        Day = day;
        Start = start;
        End = end;
    }

    /// <summary>The day the window opens on. A wrapping window ends on the following day.</summary>
    public DayOfWeek Day { get; }

    /// <summary>Inclusive start, at minute resolution.</summary>
    public TimeOnly Start { get; }

    /// <summary>Exclusive end. At or before <see cref="Start"/> means the window wraps past midnight.</summary>
    public TimeOnly End { get; }

    /// <summary>True when this window runs past midnight into the following day.</summary>
    public bool WrapsMidnight => End <= Start;

    /// <summary>Length of the window, accounting for midnight wrap.</summary>
    public TimeSpan Duration =>
        WrapsMidnight
            ? TimeSpan.FromDays(1) - (Start - End)
            : End - Start;

    /// <summary>
    /// The indices into a <see cref="WeeklyMask"/> that this window covers,
    /// wrapping around the end of the week where necessary.
    /// </summary>
    public IEnumerable<int> MinuteIndices()
    {
        var startIndex = WeeklyMask.IndexOf(Day, Start);
        var length = (int)Duration.TotalMinutes;

        for (var offset = 0; offset < length; offset++)
        {
            yield return (startIndex + offset) % WeeklyMask.MinutesPerWeek;
        }
    }

    public override string ToString() =>
        $"{Day} {Start:HH\\:mm}-{End:HH\\:mm}{(WrapsMidnight ? " (+1d)" : string.Empty)}";
}
