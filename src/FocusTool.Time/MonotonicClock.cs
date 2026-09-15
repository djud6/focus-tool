using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace FocusTool.Time;

/// <summary>
/// A clock that only ever moves forward and that the user cannot set.
/// </summary>
/// <remarks>
/// Used to measure how much time has passed between two trusted readings, so
/// that a countdown keeps advancing between network syncs without ever consulting
/// the system clock.
/// </remarks>
public interface IMonotonicClock
{
    /// <summary>
    /// Elapsed 100-nanosecond intervals since the machine booted, matching the
    /// resolution of <see cref="TimeSpan.Ticks"/>. Resets at boot, which is how
    /// a reboot is detected.
    /// </summary>
    long Ticks { get; }
}

/// <summary>
/// Backed by the Windows interrupt time, which keeps counting while the machine
/// sleeps and is unaffected by setting the system clock.
/// </summary>
/// <remarks>
/// The choice of counter matters more than it looks.
///
/// The obvious candidates, the tick count and the unbiased interrupt time, both
/// exclude time spent asleep. A laptop closed overnight in the middle of a
/// seven-day wait would come back having credited nothing for those hours, and
/// the wait would silently stretch. Worse, it would be exploitable: suspend the
/// machine and the countdown stops.
///
/// The biased interrupt time includes sleep and is still immune to clock
/// changes, which is exactly the combination required.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed partial class InterruptTimeClock : IMonotonicClock
{
    public long Ticks
    {
        get
        {
            QueryInterruptTime(out var interruptTime);
            return (long)interruptTime;
        }
    }

    [LibraryImport("kernelbase.dll")]
    private static partial void QueryInterruptTime(out ulong lpInterruptTime);
}
