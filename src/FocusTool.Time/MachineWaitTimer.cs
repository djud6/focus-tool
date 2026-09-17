namespace FocusTool.Time;

/// <summary>
/// Measures a wait on this machine alone, so it keeps counting with no internet,
/// without trusting the system clock.
/// </summary>
/// <remarks>
/// The seven-day rule wait is measured by the remote store and only advances on
/// trusted time, which is right for rules but means it cannot progress offline.
/// This timer is for a wait that has to work offline too, and it gets there
/// without the system clock, which can be moved forward to finish any wait in a
/// minute.
///
/// <b>While the machine is on or asleep</b> it credits the monotonic clock: the
/// biased interrupt time, which keeps counting through sleep and cannot be set.
///
/// <b>Across a reboot</b> the monotonic clock restarts near zero. Time the machine
/// spent off cannot be measured locally, so only the time since boot is credited.
/// That can undercount, never overcount, because at least that much really passed.
///
/// <b>When trusted time is available</b> it tops up. If trusted time says more has
/// passed since the last trusted reading than the machine counted, typically the
/// hours it was switched off, the difference is credited, up to
/// <see cref="MaxTopUp"/> per gap, matching the rule wait's cap.
///
/// Like <see cref="UnlockCountdown"/>, it stores accumulated elapsed time rather
/// than a deadline, so there is no target timestamp for a moved clock to reach.
/// </remarks>
public sealed record MachineWaitTimer
{
    /// <summary>The most a single trusted top-up may add, as with the rule wait.</summary>
    public static readonly TimeSpan MaxTopUp = UnlockCountdown.MaxSingleCredit;

    /// <summary>Time credited so far.</summary>
    public TimeSpan Elapsed { get; init; }

    /// <summary>The monotonic reading the last credit was measured to.</summary>
    public long LastMonotonicTicks { get; init; }

    /// <summary>The last trusted instant seen, or null if there has not been one.</summary>
    public DateTimeOffset? LastTrustedUtc { get; init; }

    /// <summary><see cref="Elapsed"/> as it stood at <see cref="LastTrustedUtc"/>.</summary>
    public TimeSpan ElapsedAtLastTrusted { get; init; }

    /// <summary>A timer starting now.</summary>
    public static MachineWaitTimer Start(long monotonicTicks, DateTimeOffset? trustedNowUtc) => new()
    {
        LastMonotonicTicks = monotonicTicks,
        LastTrustedUtc = trustedNowUtc
    };

    /// <summary>Credits the time passed since the last reading.</summary>
    public TimerAdvance Advance(long monotonicTicks, DateTimeOffset? trustedNowUtc)
    {
        var rebooted = monotonicTicks < LastMonotonicTicks;

        // After a reboot the counter measures only the time since boot, which is a
        // floor on what really passed. Before one, the difference is exact.
        var local = TimeSpan.FromTicks(rebooted ? monotonicTicks : monotonicTicks - LastMonotonicTicks);
        var elapsed = Elapsed + local;

        var topUp = TimeSpan.Zero;
        var capped = false;
        var lastTrusted = LastTrustedUtc;
        var elapsedAtTrusted = ElapsedAtLastTrusted;

        if (trustedNowUtc is { } trusted)
        {
            if (lastTrusted is { } previous && trusted > previous)
            {
                var realGap = trusted - previous;
                var counted = elapsed - elapsedAtTrusted;

                if (realGap > counted)
                {
                    topUp = realGap - counted;
                    if (topUp > MaxTopUp)
                    {
                        topUp = MaxTopUp;
                        capped = true;
                    }

                    elapsed += topUp;
                }
            }

            // Never moves the baseline backwards, so a trusted reading that somehow
            // went back in time cannot be used to credit the same stretch twice.
            if (lastTrusted is null || trusted > lastTrusted)
            {
                lastTrusted = trusted;
                elapsedAtTrusted = elapsed;
            }
        }

        return new TimerAdvance(
            this with
            {
                Elapsed = elapsed,
                LastMonotonicTicks = monotonicTicks,
                LastTrustedUtc = lastTrusted,
                ElapsedAtLastTrusted = elapsedAtTrusted
            },
            local,
            topUp,
            rebooted,
            capped);
    }
}

/// <param name="TopUpCapped">
/// True when trusted time said more had passed than the cap allows. Worth
/// recording: it is either a long absence or a reading worth looking at.
/// </param>
public sealed record TimerAdvance(
    MachineWaitTimer Timer,
    TimeSpan CreditedLocally,
    TimeSpan CreditedFromTrustedTime,
    bool RebootDetected,
    bool TopUpCapped);
