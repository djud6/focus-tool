using System.Globalization;
using System.Text.RegularExpressions;

namespace FocusTool.Personal;

// ── Intake: messy input in, drafts out ───────────────────────────────────────

/// <summary>A task read from a brain dump, not yet saved. The person reviews it first.</summary>
/// <param name="DueDate">When it is due, if the input said ("essay due Friday"). Null otherwise.</param>
public sealed record TaskDraft(string Title, int? EstimateMinutes, string? Notes = null, DateOnly? DueDate = null);

/// <summary>A weekly event read from input, e.g. a class from a timetable. Not yet saved.</summary>
public sealed record EventDraft(string Title, DayOfWeek Day, TimeOnly Start, TimeOnly End, string? Notes = null);

/// <summary>A file handed to intake alongside the text, such as a timetable PDF.</summary>
public sealed record IntakeAttachment(string Name, string MediaType, byte[] Content);

public sealed record IntakeRequest(string Text, IReadOnlyList<IntakeAttachment> Attachments);

/// <param name="Source">Which extractor produced this, so the UI can say so.</param>
/// <param name="Notice">
/// Something the person should know about how this was read, such as the AI reader
/// being unavailable and the line reader answering instead. Null when there is
/// nothing to say.
/// </param>
public sealed record IntakeResult(
    string Source,
    IReadOnlyList<TaskDraft> Tasks,
    IReadOnlyList<EventDraft> Events,
    string? Notice = null);

/// <summary>Turns a brain dump, and any attached files, into drafts.</summary>
/// <remarks>
/// The seam the AI step plugs into. Everything after it (review, saving, planning)
/// works on drafts and does not care which extractor made them. An extractor never
/// saves anything and never schedules: it only reads.
/// </remarks>
public interface ITaskExtractor
{
    /// <summary>Whether this extractor can read the attachments in the request.</summary>
    bool CanRead(IntakeRequest request);

    Task<IntakeResult> ExtractAsync(IntakeRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// The extractor that needs no AI: one task per line, with an optional duration.
/// </summary>
/// <remarks>
/// Understands "Essay intro 50m", "- Read chapter 3 (1h30)", "Laundry", "1.5h revise
/// notes". Bullets, numbering and checkboxes are stripped. A line with no duration
/// gets no estimate, and the planner gives it one block.
///
/// It cannot read attachments, but it still answers a request that has them: the
/// text is read and the files are left alone, with a notice saying so. Refusing the
/// whole request would lose the typed part, and saying nothing would make a
/// timetable look read when it was not.
/// </remarks>
public sealed partial class LineTaskExtractor : ITaskExtractor
{
    public const string SourceName = "lines";

    public const string AttachmentsNotRead =
        "PDFs need AI reading turned on, so the attached files were not read. Only the typed text was.";

    public bool CanRead(IntakeRequest request) => true;

    public Task<IntakeResult> ExtractAsync(IntakeRequest request, CancellationToken cancellationToken = default)
    {
        var tasks = request.Text
            .Split('\n')
            .Select(ParseLine)
            .OfType<TaskDraft>()
            .ToList();

        var notice = request.Attachments.Count > 0 ? AttachmentsNotRead : null;

        return Task.FromResult(new IntakeResult(SourceName, tasks, [], notice));
    }

    public static TaskDraft? ParseLine(string line)
    {
        var text = Bullet().Replace(line.Trim(), "");

        var minutes = 0;
        var found = false;

        text = HoursAndMinutes().Replace(text, m =>
        {
            found = true;
            minutes += int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 60
                + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            return " ";
        });
        text = Hours().Replace(text, m =>
        {
            found = true;
            minutes += (int)Math.Round(double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture) * 60);
            return " ";
        });
        text = Minutes().Replace(text, m =>
        {
            found = true;
            minutes += int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            return " ";
        });

        // What is left of "(1h30)" or "Essay - 50m" once the duration is gone.
        text = Leftovers().Replace(text, " ");
        text = Spaces().Replace(text, " ").Trim(' ', '-', '–', ':', ',', '(', ')', '[', ']');

        if (text.Length == 0) return null;
        if (text.Length > 200) text = text[..200].TrimEnd();

        int? estimate = found && minutes is > 0 and <= 24 * 60 ? minutes : null;
        return new TaskDraft(text, estimate);
    }

    // Numbering needs a space after it, so the "1." of "1.5h" is not taken for one.
    [GeneratedRegex(@"^(?:[-*•·>]+|\d+[.)](?=\s)|\[[ xX]?\])\s*")]
    private static partial Regex Bullet();

    // "1h30", "1 h 30m".
    [GeneratedRegex(@"(?<![\w.])(\d+)\s*h\s*(\d{1,2})\s*(?:m|min|mins)?(?![\w])", RegexOptions.IgnoreCase)]
    private static partial Regex HoursAndMinutes();

    [GeneratedRegex(@"(?<![\w.])(\d+(?:[.,]\d+)?)\s*(?:h|hr|hrs|hour|hours)(?![a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex Hours();

    [GeneratedRegex(@"(?<![\w.])(\d+)\s*(?:m|min|mins|minute|minutes)(?![a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex Minutes();

    [GeneratedRegex(@"\(\s*\)|\[\s*\]|\s[-–:]\s*$")]
    private static partial Regex Leftovers();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();
}

/// <summary>The services the AI reader can use, and what each expects.</summary>
/// <remarks>
/// Groq is the default because its free tier needs no card, so a student can turn AI
/// reading on without paying. Anthropic is the option for better PDF and table reading:
/// it reads the PDF itself, where Groq only gets the text pulled out of it here.
/// </remarks>
public static class AiProviders
{
    public const string Groq = "groq";

    public const string Anthropic = "anthropic";

    /// <summary>
    /// Groq's default. A production model that supports strict structured outputs, so
    /// the reply is held to the draft shape rather than merely asked to match it.
    /// </summary>
    public const string GroqDefaultModel = "openai/gpt-oss-120b";

    public const string AnthropicDefaultModel = "claude-haiku-5-5";

    public static IReadOnlyList<string> All { get; } = [Groq, Anthropic];

    public static bool IsKnown(string? provider) => provider is Groq or Anthropic;

    /// <summary>How that service's keys start, which is all that is checked before saving one.</summary>
    public static string KeyPrefix(string provider) => provider switch
    {
        Groq => "gsk_",
        Anthropic => "sk-ant-",
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, "Unknown AI provider.")
    };

    public static string DefaultModel(string provider) => provider switch
    {
        Groq => GroqDefaultModel,
        Anthropic => AnthropicDefaultModel,
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, "Unknown AI provider.")
    };
}

/// <summary>Whether AI reading is on, and with what. Never the key.</summary>
public sealed record AiIntakeState(bool Configured, string? Provider, string? Model)
{
    public static AiIntakeState Off { get; } = new(false, null, null);
}

/// <summary>The AI reader's settings, as the API sees them: what is set, and setting it.</summary>
/// <remarks>
/// An interface here so the planning endpoints can turn AI reading on and off without
/// referencing the assembly that talks to the model. The key goes in and never comes
/// back out: there is deliberately no way to read it through this.
/// </remarks>
public interface IAiIntakeSettings
{
    AiIntakeState State { get; }

    /// <param name="provider">One of <see cref="AiProviders.All"/>.</param>
    /// <param name="model">Null for the provider's default.</param>
    void Configure(string provider, string apiKey, string? model);

    void Clear();
}

// ── Recurring events: classes and anything else that repeats weekly ───────────

public sealed record RecurringEvent
{
    public RecurringEvent(Guid id, string title, DayOfWeek day, TimeOnly start, TimeOnly end, string? notes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (end <= start) throw new ArgumentException("A recurring event ends after it starts, on the same day.", nameof(end));

        Id = id;
        Title = title.Trim();
        Day = day;
        Start = start;
        End = end;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    public Guid Id { get; }
    public string Title { get; }
    public DayOfWeek Day { get; }
    public TimeOnly Start { get; }
    public TimeOnly End { get; }
    public string? Notes { get; }
}

public interface IRecurringEventStore
{
    Task<IReadOnlyList<RecurringEvent>> AllAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(RecurringEvent recurringEvent, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

// ── The day plan ──────────────────────────────────────────────────────────────

public enum PlanBlockKind
{
    Focus = 0,
    Break = 1,
    Event = 2,
    Lunch = 3
}

/// <param name="TaskId">The task a focus block is for. Null for every other kind.</param>
public sealed record PlanBlock(TimeOnly Start, TimeOnly End, PlanBlockKind Kind, string Title, Guid? TaskId = null)
{
    public int Minutes => (int)(End - Start).TotalMinutes;
}

public interface IPlanStore
{
    Task<IReadOnlyList<PlanBlock>> ForDateAsync(DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>Replaces the whole plan for a day.</summary>
    Task SaveAsync(DateOnly date, IReadOnlyList<PlanBlock> blocks, CancellationToken cancellationToken = default);
}

public sealed record PlanSettings(
    int FocusMinutes = 25,
    int ShortBreakMinutes = 5,
    int LongBreakMinutes = 15,
    int LongBreakEvery = 4,
    TimeOnly? DayStart = null,
    TimeOnly? DayEnd = null,
    TimeOnly? LunchStart = null,
    int LunchMinutes = 45)
{
    public static PlanSettings Default { get; } = new();

    public TimeOnly Start => DayStart ?? new TimeOnly(9, 0);
    public TimeOnly End => DayEnd ?? new TimeOnly(22, 0);

    /// <summary>A problem to show, or null when the settings make sense.</summary>
    public string? Problem() =>
        FocusMinutes is < 10 or > 180 ? "A focus block is between 10 and 180 minutes."
        : ShortBreakMinutes is < 0 or > 60 || LongBreakMinutes is < 0 or > 90 ? "Breaks are at most an hour and a half."
        : LongBreakEvery is < 1 or > 12 ? "A long break comes every 1 to 12 blocks."
        : End <= Start ? "The day has to end after it starts."
        : LunchMinutes is < 0 or > 180 ? "Lunch is at most three hours."
        : null;
}

/// <summary>Something the planner has to schedule.</summary>
public sealed record PlannerTask(Guid Id, string Title, int Minutes);

/// <summary>What would not fit, and how much of it.</summary>
public sealed record Unplaced(Guid TaskId, string Title, int Minutes);

public sealed record PlanResult(IReadOnlyList<PlanBlock> Blocks, IReadOnlyList<Unplaced> Unplaced);

/// <summary>Lays out a day: focus blocks for each task, breaks between them, around fixed events.</summary>
/// <remarks>
/// Deterministic and dumb on purpose. Tasks are placed in the order given, split into
/// focus-length chunks; a short break follows each chunk and a long one every few. A
/// fixed event or lunch counts as the break before it. Whatever does not fit by the end
/// of the day is returned as unplaced rather than squeezed in, because a plan that
/// cannot be done is worse than an honest one that leaves things for tomorrow.
/// </remarks>
public static class DayPlanner
{
    /// <summary>Chunks shorter than this are not worth a block of their own.</summary>
    public const int MinimumChunk = 10;

    public static PlanResult Plan(
        PlanSettings settings,
        TimeOnly from,
        IReadOnlyList<PlanBlock> fixedBlocks,
        IReadOnlyList<PlannerTask> tasks)
    {
        var start = from > settings.Start ? from : settings.Start;
        var end = settings.End;

        var busy = fixedBlocks.Where(b => b.End > start && b.Start < end).ToList();
        if (settings.LunchStart is { } lunch && settings.LunchMinutes > 0)
        {
            var lunchEnd = lunch.AddMinutes(settings.LunchMinutes);
            var clashes = busy.Any(b => b.Start < lunchEnd && b.End > lunch);
            if (lunchEnd > start && !clashes && lunchEnd > lunch) busy.Add(new PlanBlock(lunch, lunchEnd, PlanBlockKind.Lunch, "Lunch"));
        }
        busy.Sort((a, b) => a.Start.CompareTo(b.Start));

        var free = FreeIntervals(start, end, busy);
        var blocks = new List<PlanBlock>(busy);
        var unplaced = new List<Unplaced>();

        var slot = 0;
        var cursor = free.Count > 0 ? free[0].Start : end;
        var sinceLongBreak = 0;

        foreach (var task in tasks)
        {
            var left = Math.Max(task.Minutes, MinimumChunk);

            while (left > 0 && slot < free.Count)
            {
                var room = (int)(free[slot].End - cursor).TotalMinutes;
                var chunk = Math.Min(left, settings.FocusMinutes);

                // A leftover too small for its own block rides along with this one.
                if (left - chunk is > 0 and < MinimumChunk && left <= room) chunk = left;

                if (chunk > room)
                {
                    if (room >= MinimumChunk + 5) chunk = room;
                    else
                    {
                        NextSlot();
                        continue;
                    }
                }

                var blockEnd = cursor.AddMinutes(chunk);
                blocks.Add(new PlanBlock(cursor, blockEnd, PlanBlockKind.Focus, task.Title, task.Id));
                cursor = blockEnd;
                left -= chunk;
                sinceLongBreak++;

                var breakMinutes = sinceLongBreak >= settings.LongBreakEvery
                    ? settings.LongBreakMinutes
                    : settings.ShortBreakMinutes;

                if (breakMinutes > 0 && cursor.AddMinutes(breakMinutes) <= free[slot].End && cursor.AddMinutes(breakMinutes) > cursor)
                {
                    var isLong = sinceLongBreak >= settings.LongBreakEvery;
                    blocks.Add(new PlanBlock(cursor, cursor.AddMinutes(breakMinutes), PlanBlockKind.Break,
                        isLong ? "Long break" : "Short break"));
                    cursor = cursor.AddMinutes(breakMinutes);
                    if (isLong) sinceLongBreak = 0;
                }
                else
                {
                    // The event or the end of the free time is the break.
                    NextSlot();
                    sinceLongBreak = 0;
                }
            }

            if (left > 0) unplaced.Add(new Unplaced(task.Id, task.Title, left));
        }

        // A break that ends the day is not a plan; drop a trailing one.
        blocks.Sort((a, b) => a.Start.CompareTo(b.Start));
        var lastFocusEnd = blocks.Where(b => b.Kind == PlanBlockKind.Focus).Select(b => (TimeOnly?)b.End).LastOrDefault();
        blocks.RemoveAll(b => b.Kind == PlanBlockKind.Break && (lastFocusEnd is null || b.Start >= lastFocusEnd));

        return new PlanResult(blocks, unplaced);

        void NextSlot()
        {
            slot++;
            if (slot < free.Count) cursor = free[slot].Start;
        }
    }

    private static List<(TimeOnly Start, TimeOnly End)> FreeIntervals(TimeOnly start, TimeOnly end, List<PlanBlock> busy)
    {
        var free = new List<(TimeOnly, TimeOnly)>();
        var cursor = start;

        foreach (var block in busy)
        {
            if (block.Start > cursor) free.Add((cursor, block.Start < end ? block.Start : end));
            if (block.End > cursor) cursor = block.End;
            if (cursor >= end) break;
        }

        if (cursor < end) free.Add((cursor, end));
        return free.Where(f => (f.Item2 - f.Item1).TotalMinutes >= MinimumChunk).ToList();
    }
}
