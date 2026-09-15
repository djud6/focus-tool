namespace FocusTool.Time;

/// <summary>
/// How far through its seven-day wait a pending unlock request is.
/// </summary>
/// <remarks>
/// The important design choice here is that this stores <b>accumulated elapsed
/// time</b> rather than a target timestamp to count down to.
///
/// A target timestamp is a number that has to be compared against a clock, and
/// every comparison is an opportunity for a clock that has been moved. Elapsed
/// time only ever changes by increments that were explicitly credited, so there
/// is no clock to lie to. The worst a tampered clock can achieve is to stop the
/// credits, which pauses the wait rather than shortening it. That is the right
/// direction to fail in.
/// </remarks>
public sealed record UnlockCountdown
{
    /// <summary>Seven days. One number, no variants.</summary>
    public static readonly TimeSpan Required = TimeSpan.FromDays(7);

    /// <summary>
    /// The most time any single credit may add.
    /// </summary>
    /// <remarks>
    /// Bounds the damage from one wild reading that somehow passed agreement, and
    /// guarantees no single credit can complete a seven-day wait on its own. It is
    /// not the main defence against forgery, which is the requirement that an
    /// authenticated source agrees.
    ///
    /// Sized at two days deliberately. Synchronisation runs every fifteen minutes
    /// while online, so in normal operation the cap never comes near being hit.
    /// It only applies after a gap, and the common gaps are a laptop closed
    /// overnight or switched off for a weekend, both of which must be credited in
    /// full or the tool would be punishing ordinary life rather than tampering.
    ///
    /// A genuinely long absence, a fortnight away with the machine off, credits
    /// only this much on the first synchronisation back. That cost is accepted,
    /// because it errs toward waiting longer.
    /// </remarks>
    public static readonly TimeSpan MaxSingleCredit = TimeSpan.FromDays(2);

    /// <summary>Credited time so far.</summary>
    public TimeSpan Elapsed { get; init; } = TimeSpan.Zero;

    /// <summary>
    /// The trusted instant the last credit was measured from, or null before the
    /// first reading. The first reading establishes a baseline and credits
    /// nothing, because there is no earlier point to measure from.
    /// </summary>
    public DateTimeOffset? LastCreditedTrustedUtc { get; init; }

    public bool IsComplete => Elapsed >= Required;

    public TimeSpan Remaining => Elapsed >= Required ? TimeSpan.Zero : Required - Elapsed;

    /// <summary>A freshly opened request, or one whose wait has been restarted.</summary>
    public static UnlockCountdown Start() => new();

    /// <summary>
    /// Restarts the wait from zero.
    /// </summary>
    /// <remarks>
    /// Called whenever a pending request is edited. Any change to what is being
    /// asked for costs the full seven days again, which is what stops a request
    /// being nudged toward something more appealing while the clock keeps running.
    /// </remarks>
    public UnlockCountdown Reset() => new();

    /// <summary>
    /// Credits the time that has passed since the last reading.
    /// </summary>
    public CreditOutcome Credit(DateTimeOffset trustedNowUtc)
    {
        if (LastCreditedTrustedUtc is null)
        {
            return new CreditOutcome(
                this with { LastCreditedTrustedUtc = trustedNowUtc },
                Credited: TimeSpan.Zero,
                CapApplied: false,
                WentBackwards: false);
        }

        var delta = trustedNowUtc - LastCreditedTrustedUtc.Value;

        if (delta < TimeSpan.Zero)
        {
            // Trusted time should never move backwards, because the clock keeps a
            // high-water mark. If it somehow does, credit nothing and leave the
            // baseline alone, so the anomaly cannot be used to rewind the wait.
            return new CreditOutcome(this, TimeSpan.Zero, CapApplied: false, WentBackwards: true);
        }

        var capApplied = delta > MaxSingleCredit;
        var credited = capApplied ? MaxSingleCredit : delta;

        return new CreditOutcome(
            this with
            {
                Elapsed = Elapsed + credited,
                LastCreditedTrustedUtc = trustedNowUtc
            },
            credited,
            capApplied,
            WentBackwards: false);
    }
}

/// <param name="CapApplied">
/// True when the credit was clipped. Worth recording as a tamper event, because
/// it means either a long offline stretch or a reading that should not have
/// passed agreement, and both are worth being able to see later.
/// </param>
public sealed record CreditOutcome(
    UnlockCountdown Countdown,
    TimeSpan Credited,
    bool CapApplied,
    bool WentBackwards);
