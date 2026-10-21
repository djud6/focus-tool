using FocusTool.Contracts.Insight;

namespace FocusTool.Insight;

/// <summary>Neutral counts for one local day.</summary>
public sealed record InsightDay
{
    public required DateOnly Date { get; init; }
    public int TasksPlanned { get; init; }
    public int TasksCompleted { get; init; }
    public int BlocksTriggered { get; init; }
    public int UnlockRequestsOpened { get; init; }
    public int UnlockRequestsAbandoned { get; init; }
    public int TamperEvents { get; init; }
    public int PomodoroSessionsCompleted { get; init; }
}

/// <summary>How often one pattern was blocked. The four-week figure is a mean per week.</summary>
public sealed record BlockCounts(int Today, int ThisWeek, double FourWeekMean);

public sealed record TrendPoint(DateOnly PeriodStart, double Value, int SampleSize);

public sealed record TrendSeries(IReadOnlyList<TrendPoint> Points);

public sealed record InsightTrends(
    DateOnly From,
    DateOnly To,
    TrendSeries CompletionRate,
    TrendSeries BlockerReliance);

/// <summary>
/// Turns stored events into the two numbers this project exists to move.
/// </summary>
/// <remarks>
/// The brief is explicit that if this cannot answer both questions from stored
/// data, the product has failed regardless of how well anything else works. The
/// questions are whether planned work is getting finished more often, and whether
/// reliance on the blocker is going down.
///
/// Presented as neutral counts. No streaks, no targets, no pass or fail framing,
/// and nothing in the shape of these types encourages it. A streak in particular
/// is a mechanic that punishes a single bad day harder than the day deserves, and
/// the point here is to notice trends, not to defend a number.
/// </remarks>
public sealed class Scoreboard
{
    private readonly IInsightReader _reader;

    public Scoreboard(IInsightReader reader) =>
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));

    /// <summary>
    /// One row per day in range, including days where nothing happened.
    /// </summary>
    /// <param name="timeZone">
    /// Events are stored in Coordinated Universal Time; days are local. Supplied
    /// rather than assumed, so the effective timezone, which lags a system change
    /// by a day, is the one that decides which day an event lands on.
    /// </param>
    public async Task<IReadOnlyList<InsightDay>> DailyAsync(
        DateOnly from,
        DateOnly to,
        TimeZoneInfo timeZone,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        if (to < from) (from, to) = (to, from);

        var counters = new Dictionary<DateOnly, Counters>();

        // Empty days are represented, not omitted. A gap in a chart reads as "no
        // data"; a zero reads as "nothing happened", and they are different.
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            counters[day] = new Counters();
        }

        var query = new InsightQuery(StartOfDayUtc(from, timeZone), EndOfDayUtc(to, timeZone));

        await foreach (var e in _reader.QueryAsync(query, cancellationToken).ConfigureAwait(false))
        {
            var localDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(e.TrustedUtc, timeZone).DateTime);

            if (!counters.TryGetValue(localDay, out var counter)) continue;

            Apply(counter, e);
        }

        return counters
            .OrderBy(pair => pair.Key)
            .Select(pair => pair.Value.ToDay(pair.Key))
            .ToArray();
    }

    /// <summary>
    /// The two trend lines, bucketed by week.
    /// </summary>
    /// <remarks>
    /// Weekly rather than daily on purpose. Daily completion rates swing wildly on
    /// small numbers, and a single day with two tasks planned would dominate a
    /// chart. A week is long enough to mean something and short enough to notice a
    /// change within a month or two.
    /// </remarks>
    public async Task<InsightTrends> TrendsAsync(
        DateOnly from,
        DateOnly to,
        TimeZoneInfo timeZone,
        CancellationToken cancellationToken = default)
    {
        if (to < from) (from, to) = (to, from);

        var days = await DailyAsync(from, to, timeZone, cancellationToken).ConfigureAwait(false);

        var weeks = days
            .GroupBy(StartOfWeek)
            .OrderBy(group => group.Key)
            .ToArray();

        var completion = new List<TrendPoint>();
        var reliance = new List<TrendPoint>();

        foreach (var week in weeks)
        {
            var planned = week.Sum(d => d.TasksPlanned);
            var completed = week.Sum(d => d.TasksCompleted);

            // A week with nothing planned has no completion rate. Reporting zero
            // would read as total failure when the truth is that nothing was asked.
            if (planned > 0)
            {
                completion.Add(new TrendPoint(week.Key, (double)completed / planned, planned));
            }

            var blocks = week.Sum(d => d.BlocksTriggered);
            var requests = week.Sum(d => d.UnlockRequestsOpened);
            var tampers = week.Sum(d => d.TamperEvents);

            reliance.Add(new TrendPoint(week.Key, blocks + requests + tampers, week.Count()));
        }

        return new InsightTrends(from, to, new TrendSeries(completion), new TrendSeries(reliance));
    }

    /// <summary>
    /// How often one pattern has been blocked: today, this week, and the mean of the
    /// four weeks before it. What the block page shows, and nothing more.
    /// </summary>
    /// <remarks>
    /// The same comparison the Insight screen makes, this week against the previous
    /// four, so the block page and the scoreboard never tell two different stories.
    /// </remarks>
    public async Task<BlockCounts> BlockCountsAsync(
        string pattern,
        DateOnly today,
        TimeZoneInfo timeZone,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        ArgumentNullException.ThrowIfNull(timeZone);

        var weekStart = StartOfWeek(today);
        var from = weekStart.AddDays(-28);

        int todayCount = 0, thisWeek = 0, previousFour = 0;

        var query = new InsightQuery(
            StartOfDayUtc(from, timeZone),
            EndOfDayUtc(today, timeZone),
            WatchedKinds.EnforcementCategory,
            WatchedKinds.BlockTriggered);

        await foreach (var e in _reader.QueryAsync(query, cancellationToken).ConfigureAwait(false))
        {
            if (!e.Tags.TryGetValue("pattern", out var tagged) || !string.Equals(tagged, pattern, StringComparison.Ordinal))
            {
                continue;
            }

            var localDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(e.TrustedUtc, timeZone).DateTime);

            if (localDay == today) todayCount++;
            if (localDay >= weekStart) thisWeek++;
            else previousFour++;
        }

        return new BlockCounts(todayCount, thisWeek, previousFour / 4.0);
    }

    private static DateOnly StartOfWeek(InsightDay day) => StartOfWeek(day.Date);

    private static DateOnly StartOfWeek(DateOnly date)
    {
        var offset = ((int)date.DayOfWeek + 6) % 7; // Weeks start on Monday.
        return date.AddDays(-offset);
    }

    private static void Apply(Counters counter, InsightEvent e)
    {
        if (WatchedKinds.TamperKinds.Contains(e.Kind))
        {
            counter.TamperEvents++;
            return;
        }

        switch (e.Category, e.Kind)
        {
            case (WatchedKinds.TasksCategory, WatchedKinds.TaskPlanned):
                counter.TasksPlanned++;
                break;

            case (WatchedKinds.TasksCategory, WatchedKinds.TaskCompleted):
                counter.TasksCompleted++;
                break;

            case (WatchedKinds.PomodoroCategory, WatchedKinds.SessionCompleted):
                counter.PomodoroSessionsCompleted++;
                break;

            case (WatchedKinds.EnforcementCategory, WatchedKinds.BlockTriggered):
                counter.BlocksTriggered++;
                break;

            case (WatchedKinds.EnforcementCategory, WatchedKinds.UnlockRequested):
                counter.UnlockRequestsOpened++;
                break;

            case (WatchedKinds.EnforcementCategory, WatchedKinds.UnlockRequestAbandoned):
                counter.UnlockRequestsAbandoned++;
                break;
        }
    }

    private static DateTimeOffset StartOfDayUtc(DateOnly day, TimeZoneInfo timeZone) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), timeZone.GetUtcOffset(day.ToDateTime(TimeOnly.MinValue)))
            .ToUniversalTime();

    private static DateTimeOffset EndOfDayUtc(DateOnly day, TimeZoneInfo timeZone) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MaxValue), timeZone.GetUtcOffset(day.ToDateTime(TimeOnly.MaxValue)))
            .ToUniversalTime();

    private sealed class Counters
    {
        public int TasksPlanned;
        public int TasksCompleted;
        public int BlocksTriggered;
        public int UnlockRequestsOpened;
        public int UnlockRequestsAbandoned;
        public int TamperEvents;
        public int PomodoroSessionsCompleted;

        public InsightDay ToDay(DateOnly date) => new()
        {
            Date = date,
            TasksPlanned = TasksPlanned,
            TasksCompleted = TasksCompleted,
            BlocksTriggered = BlocksTriggered,
            UnlockRequestsOpened = UnlockRequestsOpened,
            UnlockRequestsAbandoned = UnlockRequestsAbandoned,
            TamperEvents = TamperEvents,
            PomodoroSessionsCompleted = PomodoroSessionsCompleted
        };
    }
}
