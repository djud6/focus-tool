namespace FocusTool.Time;

public enum TrustedTimeState
{
    /// <summary>No believable reading. Countdowns pause; restrictions stay enforced.</summary>
    Untrusted = 0,
    Trusted = 1
}

public sealed record TrustedTimeStatus
{
    public required TrustedTimeState State { get; init; }
    public DateTimeOffset? NowUtc { get; init; }
    public int AgreeingSources { get; init; }
    public TimeSpan Spread { get; init; }
    public TimeAgreementFailure LastFailure { get; init; }

    /// <summary>True when a reading was rejected for being earlier than time already seen.</summary>
    public bool RejectedForMovingBackwards { get; init; }

    /// <summary>
    /// True when a reading was rejected for jumping implausibly far ahead. Worth
    /// logging loudly: it means either a forged source or something badly broken.
    /// </summary>
    public bool RejectedForJumpingForward { get; init; }
}

/// <summary>The one place anything in this product may ask what time it is.</summary>
public interface ITrustedClock
{
    TrustedTimeStatus Status { get; }

    /// <summary>The current instant, or null when time is not trusted.</summary>
    DateTimeOffset? TryGetNowUtc();

    /// <summary>Queries the sources and updates the anchor.</summary>
    Task<TrustedTimeStatus> SynchroniseAsync(CancellationToken cancellationToken = default);
}

/// <summary>Persistence for the furthest-forward instant ever observed.</summary>
/// <remarks>
/// Declared here rather than in the storage assembly so that this module never
/// depends on storage, and storage depends on this. The interface is the seam.
/// </remarks>
public interface ITimeAnchorStore
{
    Task<DateTimeOffset?> LoadHighWaterUtcAsync(CancellationToken cancellationToken = default);

    Task SaveHighWaterUtcAsync(DateTimeOffset highWaterUtc, CancellationToken cancellationToken = default);
}

/// <summary>
/// Combines several independent time sources with a monotonic counter to produce
/// a clock that cannot be moved backwards and does not consult the system clock.
/// </summary>
/// <remarks>
/// How it holds together:
///
/// A successful synchronisation records an <i>anchor</i>: the agreed instant,
/// paired with the monotonic counter at the moment it was read. Between syncs the
/// current instant is the anchor plus however far the monotonic counter has
/// advanced. Setting the Windows clock affects neither half.
///
/// Every accepted reading must be at or after the furthest-forward instant ever
/// seen, which is persisted. So rolling the clock back, or feeding an earlier
/// time from a forged source, cannot rewind anything. The worst available outcome
/// is that time becomes untrusted and countdowns pause.
///
/// The anchor deliberately lives only in memory. After a restart there is no
/// anchor, so time is untrusted until a fresh synchronisation succeeds. That is
/// the correct default: it is better to pause a countdown than to resume one on
/// an assumption.
/// </remarks>
public sealed class TrustedClock : ITrustedClock
{
    private readonly IReadOnlyList<ITimeSource> _sources;
    private readonly IMonotonicClock _monotonic;
    private readonly ITimeAnchorStore _anchorStore;
    private readonly TimeAgreementPolicy _policy;
    private readonly TimeSpan _sourceTimeout;
    private readonly Lock _gate = new();

    private Anchor? _anchor;
    private DateTimeOffset? _highWaterUtc;
    private bool _highWaterLoaded;
    private TrustedTimeStatus _status = new() { State = TrustedTimeState.Untrusted };

    public TrustedClock(
        IEnumerable<ITimeSource> sources,
        IMonotonicClock monotonicClock,
        ITimeAnchorStore anchorStore,
        TimeAgreementPolicy? policy = null,
        TimeSpan? sourceTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(sources);

        _sources = sources.ToArray();
        _monotonic = monotonicClock ?? throw new ArgumentNullException(nameof(monotonicClock));
        _anchorStore = anchorStore ?? throw new ArgumentNullException(nameof(anchorStore));
        _policy = policy ?? new TimeAgreementPolicy();

        // Ten seconds, not three. Every source is queried in parallel under one
        // deadline, and on a cold start each has to resolve a name and complete a
        // handshake first. Three seconds was observed failing the very first
        // synchronisation after the service starts, every time, which left
        // countdowns paused for a needless minute until the retry.
        //
        // A longer deadline costs nothing: synchronisation runs every fifteen
        // minutes and the countdown does not need sub-second accuracy.
        _sourceTimeout = sourceTimeout ?? TimeSpan.FromSeconds(10);
    }

    public TrustedTimeStatus Status
    {
        get { lock (_gate) return _status; }
    }

    public DateTimeOffset? TryGetNowUtc()
    {
        lock (_gate)
        {
            if (_anchor is not { } anchor) return null;

            var advanced = _monotonic.Ticks - anchor.MonotonicTicks;

            // The monotonic counter resets at boot. Seeing it go backwards means
            // this anchor belongs to a previous boot and must not be extrapolated.
            if (advanced < 0)
            {
                _anchor = null;
                _status = _status with { State = TrustedTimeState.Untrusted, NowUtc = null };
                return null;
            }

            var now = anchor.TrustedUtc + TimeSpan.FromTicks(advanced);

            return _highWaterUtc is { } highWater && now < highWater ? null : now;
        }
    }

    public async Task<TrustedTimeStatus> SynchroniseAsync(CancellationToken cancellationToken = default)
    {
        await EnsureHighWaterLoadedAsync(cancellationToken).ConfigureAwait(false);

        var readings = await GatherReadingsAsync(cancellationToken).ConfigureAwait(false);
        var agreement = TimeAgreement.Evaluate(readings, _policy);

        if (!agreement.Agreed || agreement.Utc is not { } agreedUtc)
        {
            return Update(new TrustedTimeStatus
            {
                State = TrustedTimeState.Untrusted,
                AgreeingSources = agreement.AgreeingSources,
                Spread = agreement.Spread,
                LastFailure = agreement.Failure
            });
        }

        DateTimeOffset? highWater;
        lock (_gate) highWater = _highWaterUtc;

        if (highWater is { } known)
        {
            if (agreedUtc < known)
            {
                // Sources agreed on a time earlier than one already observed. Either
                // the clock was rolled back and the sources are lying, or something is
                // badly wrong. Either way, refuse rather than rewind.
                return Update(new TrustedTimeStatus
                {
                    State = TrustedTimeState.Untrusted,
                    AgreeingSources = agreement.AgreeingSources,
                    Spread = agreement.Spread,
                    RejectedForMovingBackwards = true
                });
            }

            if (agreedUtc - known > _policy.MaxForwardJump)
            {
                // Accepting this would move the high-water mark somewhere no honest
                // reading could ever reach again, which would brick every future
                // synchronisation. Refusing one absurd reading is much cheaper.
                return Update(new TrustedTimeStatus
                {
                    State = TrustedTimeState.Untrusted,
                    AgreeingSources = agreement.AgreeingSources,
                    Spread = agreement.Spread,
                    RejectedForJumpingForward = true
                });
            }
        }

        // Read the monotonic counter as close to accepting the reading as possible,
        // so the anchor pairs the two with minimal drift between them.
        var monotonicTicks = _monotonic.Ticks;

        await _anchorStore.SaveHighWaterUtcAsync(agreedUtc, cancellationToken).ConfigureAwait(false);

        lock (_gate)
        {
            _anchor = new Anchor(agreedUtc, monotonicTicks);
            _highWaterUtc = agreedUtc;
        }

        return Update(new TrustedTimeStatus
        {
            State = TrustedTimeState.Trusted,
            NowUtc = agreedUtc,
            AgreeingSources = agreement.AgreeingSources,
            Spread = agreement.Spread
        });
    }

    private async Task<IReadOnlyList<TimeSourceReading>> GatherReadingsAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_sourceTimeout);

        var queries = _sources.Select(async source =>
        {
            try
            {
                var utc = await source.GetUtcAsync(timeout.Token).ConfigureAwait(false);
                return utc is { } value
                    ? new TimeSourceReading(source.Name, value, source.IsAuthenticated)
                    : null;
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // A source that fails is a source that did not respond. One bad
                // source must never take down the whole synchronisation, which is
                // the entire reason for querying several.
                return null;
            }
        });

        var results = await Task.WhenAll(queries).ConfigureAwait(false);

        return results.OfType<TimeSourceReading>().ToArray();
    }

    private async Task EnsureHighWaterLoadedAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_highWaterLoaded) return;
        }

        var stored = await _anchorStore.LoadHighWaterUtcAsync(cancellationToken).ConfigureAwait(false);

        lock (_gate)
        {
            if (_highWaterLoaded) return;
            _highWaterUtc = stored;
            _highWaterLoaded = true;
        }
    }

    private TrustedTimeStatus Update(TrustedTimeStatus status)
    {
        lock (_gate)
        {
            _status = status;
            return status;
        }
    }

    private readonly record struct Anchor(DateTimeOffset TrustedUtc, long MonotonicTicks);
}
