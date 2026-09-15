namespace FocusTool.Time;

/// <summary>One source's answer to "what time is it".</summary>
/// <param name="IsAuthenticated">
/// True when the response was cryptographically bound to the expected server,
/// which in practice means a certificate-pinned connection. This matters far more
/// than it sounds; see <see cref="TimeAgreementPolicy.RequireAuthenticatedSource"/>.
/// </param>
public sealed record TimeSourceReading(string SourceName, DateTimeOffset Utc, bool IsAuthenticated);

/// <summary>A source that can be asked the time.</summary>
public interface ITimeSource
{
    string Name { get; }

    /// <summary>True if this source's answer is bound to the server's identity.</summary>
    bool IsAuthenticated { get; }

    /// <summary>The current time, or null when the source could not be reached.</summary>
    Task<DateTimeOffset?> GetUtcAsync(CancellationToken cancellationToken = default);
}

public sealed record TimeAgreementPolicy
{
    /// <summary>How many sources must respond, and then agree.</summary>
    public int MinimumSources { get; init; } = 3;

    /// <summary>
    /// Whether at least one agreeing source must be authenticated.
    /// </summary>
    /// <remarks>
    /// Keep this on. Plain network time is unauthenticated, so an administrator
    /// can point every time server hostname at a local listener with a few lines
    /// in the hosts file and manufacture unanimous agreement on any time they
    /// like. One certificate-pinned source makes that fail, because a redirected
    /// host cannot present the pinned key, and installing a new root certificate
    /// does not help against a pin.
    ///
    /// It does not defeat someone patching the pin out of the binary. That is the
    /// honest ceiling of local time and the reason the hosted store exists.
    /// </remarks>
    public bool RequireAuthenticatedSource { get; init; } = true;

    /// <summary>How far from the median a reading may sit and still count as agreeing.</summary>
    public TimeSpan Tolerance { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How far beyond the furthest instant already observed a new reading may jump
    /// before it is refused as implausible.
    /// </summary>
    /// <remarks>
    /// This protects the high-water mark from being poisoned. Without it, a single
    /// accepted reading of the year 2200 would set the high-water mark there
    /// permanently, and every honest reading afterwards would be refused for
    /// moving backwards. The tool would be bricked by one bad response, which is a
    /// worse outcome than any it is trying to prevent.
    ///
    /// Set generously, because the legitimate case is a machine that has been
    /// switched off for a long time and the illegitimate case is absurd rather
    /// than subtle. A year comfortably separates the two.
    /// </remarks>
    public TimeSpan MaxForwardJump { get; init; } = TimeSpan.FromDays(365);
}

public enum TimeAgreementFailure
{
    None = 0,
    TooFewResponses,
    SourcesDisagreed,
    NoAuthenticatedSourceAgreed
}

public sealed record TimeAgreementResult
{
    public required bool Agreed { get; init; }

    /// <summary>The agreed time, or null when agreement failed.</summary>
    public DateTimeOffset? Utc { get; init; }

    public int AgreeingSources { get; init; }

    public int RespondingSources { get; init; }

    /// <summary>Spread across the agreeing set. Worth logging: a widening spread is a signal.</summary>
    public TimeSpan Spread { get; init; }

    public TimeAgreementFailure Failure { get; init; }
}

/// <summary>
/// Decides whether a set of readings agrees closely enough to be believed.
/// </summary>
/// <remarks>
/// Deliberately a pure function over readings that someone else fetched. Network
/// code is the hard part to test and the easy part to get right; this is the
/// reverse, so it is separated out and tested exhaustively.
/// </remarks>
public static class TimeAgreement
{
    public static TimeAgreementResult Evaluate(
        IReadOnlyList<TimeSourceReading> readings,
        TimeAgreementPolicy? policy = null)
    {
        ArgumentNullException.ThrowIfNull(readings);
        policy ??= new TimeAgreementPolicy();

        if (readings.Count < policy.MinimumSources)
        {
            return new TimeAgreementResult
            {
                Agreed = false,
                RespondingSources = readings.Count,
                Failure = TimeAgreementFailure.TooFewResponses
            };
        }

        var median = Median(readings);

        var agreeing = readings
            .Where(r => Distance(r.Utc, median) <= policy.Tolerance)
            .ToArray();

        if (agreeing.Length < policy.MinimumSources)
        {
            return new TimeAgreementResult
            {
                Agreed = false,
                RespondingSources = readings.Count,
                AgreeingSources = agreeing.Length,
                Spread = Spread(readings),
                Failure = TimeAgreementFailure.SourcesDisagreed
            };
        }

        if (policy.RequireAuthenticatedSource && !agreeing.Any(r => r.IsAuthenticated))
        {
            return new TimeAgreementResult
            {
                Agreed = false,
                RespondingSources = readings.Count,
                AgreeingSources = agreeing.Length,
                Spread = Spread(agreeing),
                Failure = TimeAgreementFailure.NoAuthenticatedSourceAgreed
            };
        }

        return new TimeAgreementResult
        {
            Agreed = true,
            Utc = Median(agreeing),
            RespondingSources = readings.Count,
            AgreeingSources = agreeing.Length,
            Spread = Spread(agreeing)
        };
    }

    /// <summary>
    /// The middle reading by time. For an even count this takes the upper of the
    /// two middle values rather than averaging them, so the result is always a
    /// time some source actually reported.
    /// </summary>
    private static DateTimeOffset Median(IReadOnlyList<TimeSourceReading> readings)
    {
        var ordered = readings.Select(r => r.Utc).OrderBy(t => t.UtcTicks).ToArray();
        return ordered[ordered.Length / 2];
    }

    private static TimeSpan Spread(IReadOnlyList<TimeSourceReading> readings)
    {
        var min = readings.Min(r => r.Utc.UtcTicks);
        var max = readings.Max(r => r.Utc.UtcTicks);
        return TimeSpan.FromTicks(max - min);
    }

    private static TimeSpan Distance(DateTimeOffset a, DateTimeOffset b) =>
        TimeSpan.FromTicks(Math.Abs(a.UtcTicks - b.UtcTicks));
}
