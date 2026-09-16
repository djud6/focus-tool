namespace FocusTool.Time;

/// <param name="FromTrustedSource">
/// False when this reading came from the machine's own clock because trusted time
/// was not available. Callers must record that fact rather than quietly using it.
/// </param>
public sealed record ScheduleReading(DateTimeOffset Utc, bool FromTrustedSource);

/// <summary>
/// A clock for deciding whether a scheduled window is open, and nothing else.
/// </summary>
/// <remarks>
/// Deliberately separate from <see cref="ITrustedClock"/> so the two can never be
/// confused at a call site. A countdown must take <see cref="ITrustedClock"/>,
/// which returns null rather than guess. Only schedule evaluation may take this.
/// </remarks>
public interface IScheduleClock
{
    ScheduleReading Now();
}

/// <summary>
/// Trusted time where possible, the machine's own clock where not.
/// </summary>
/// <remarks>
/// <b>This is the one place in the product permitted to read the system clock, and
/// the reason is a real cost that the stricter rule imposed.</b>
///
/// Trusted time survives going offline: after one successful synchronisation the
/// clock extrapolates from a monotonic counter that keeps running through sleep and
/// ignores clock changes. So a laptop offline for days still knows the time.
///
/// What it does not survive is a restart with no network. The anchor lives in
/// memory, so after a reboot offline there is no trusted reading until the machine
/// reconnects. Previously that made every schedule fail closed, which meant an
/// offline reboot locked out applications that work perfectly well offline, for as
/// long as it took to find a connection. That is an accident that happens often,
/// traded against an abuse that needs someone to be offline, reboot, and change
/// their clock on purpose.
///
/// So schedules fall back to the system clock, and every fallback is recorded. The
/// abuse it allows is moving the clock forward to open an evening window early:
/// deliberate, multi-step, and visible in the log afterwards. The brief chooses
/// recording over the pretence of prevention, and this is that choice applied.
///
/// <b>Countdowns never come here.</b> The seven-day wait is measured by the remote
/// store on its own clock, and the local countdown takes <see cref="ITrustedClock"/>,
/// which refuses to guess. Moving the system clock cannot shorten a wait by a second.
/// </remarks>
public sealed class ScheduleClock : IScheduleClock
{
    private readonly ITrustedClock _trusted;

    public ScheduleClock(ITrustedClock trusted) =>
        _trusted = trusted ?? throw new ArgumentNullException(nameof(trusted));

    public ScheduleReading Now()
    {
        if (_trusted.TryGetNowUtc() is { } trusted)
        {
            return new ScheduleReading(trusted, FromTrustedSource: true);
        }

        // The narrow, audited exception. Suppressed at this single site rather than
        // removed from the ban list, so every other use anywhere still fails the build.
#pragma warning disable RS0030 // Schedules only; see the remarks above. Never a countdown.
        return new ScheduleReading(DateTimeOffset.UtcNow, FromTrustedSource: false);
#pragma warning restore RS0030
    }

    /// <summary>
    /// How far the machine own clock is from a trusted reading. Positive means the
    /// machine is ahead of real time.
    /// </summary>
    /// <remarks>
    /// Measured the moment trusted time returns, so that a stretch spent on the
    /// system clock can be judged after the fact. Recording only that the fallback
    /// happened says little, since an offline reboot is ordinary. Recording that the
    /// clock was four hours ahead while a window was open says exactly what
    /// happened, and that is the signal worth keeping.
    /// </remarks>
    public TimeSpan DriftFrom(DateTimeOffset trusted)
    {
#pragma warning disable RS0030 // Comparing against the system clock is the entire point here.
        return DateTimeOffset.UtcNow - trusted;
#pragma warning restore RS0030
    }
}
