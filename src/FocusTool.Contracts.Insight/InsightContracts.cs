namespace FocusTool.Contracts.Insight;

/// <summary>
/// Something worth counting later.
/// </summary>
/// <param name="TrustedUtc">
/// Network-confirmed time, never the system clock. The Insight Log is evidence,
/// and evidence timestamped by a clock the user controls is not evidence.
/// </param>
/// <param name="Category">
/// Broad grouping, such as enforcement, commitment, tasks, or pomodoro.
/// </param>
/// <param name="Kind">
/// The specific event, such as BlockTriggered or UnmanagedBrowserTerminated.
/// </param>
/// <remarks>
/// <see cref="Category"/> and <see cref="Kind"/> are strings rather than enums,
/// and that is the decision which makes "the two sides share no types" literally
/// true. An enum would be a shared vocabulary that both sides must agree on and
/// extend together, so every new tamper reason would become a change to shared
/// code and a rebuild of the personal modules. Strings mean the enforcement side
/// can add a new kind without anything on the other side even recompiling.
///
/// The cost is no compile-time checking of names. Pay it, and keep the canonical
/// list of names in each side's own internal constants class.
/// </remarks>
public sealed record InsightEvent(
    Guid Id,
    DateTimeOffset TrustedUtc,
    string Category,
    string Kind,
    IReadOnlyDictionary<string, string> Tags,
    double? Value = null);

/// <summary>
/// Writes events. Both the blocker and the personal modules depend on this.
/// </summary>
/// <remarks>
/// Write-only by design. Neither side can read the other's events, because
/// neither side references <see cref="IInsightReader"/>, and the banned-symbols
/// list turns an attempt to do so into a build failure rather than a review
/// comment.
/// </remarks>
public interface IInsightSink
{
    ValueTask RecordAsync(InsightEvent insightEvent, CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads events. Referenced only by the Insight Log itself.
/// </summary>
/// <remarks>
/// This is the single sanctioned crossing point between the blocker and the
/// personal modules. It reads from both and writes to neither.
/// </remarks>
public interface IInsightReader
{
    IAsyncEnumerable<InsightEvent> QueryAsync(InsightQuery query, CancellationToken cancellationToken = default);
}

public sealed record InsightQuery(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    string? Category = null,
    string? Kind = null);
