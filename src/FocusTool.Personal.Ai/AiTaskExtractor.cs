using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FocusTool.Personal.Ai;

/// <summary>
/// Reads a brain dump, and any attached PDFs, with an AI model: assignments become task
/// drafts with estimates and due dates, a class timetable becomes weekly event drafts.
/// </summary>
/// <remarks>
/// One extractor, two services behind it, chosen by what is stored: Groq by default
/// (free tier, text only, so PDFs are turned into text on this machine first) or
/// Anthropic (reads the PDF itself). Registered above the line reader, and only able to
/// read once a key is set, so the tool works the same as before for anyone who never
/// turns it on.
///
/// Like every extractor it only reads. The reply is held to the draft shape where the
/// service can do that, and every draft is still checked before it is returned, because
/// a shape that parses can still say "25:00" or "due on the 31st of February". Anything
/// that fails a check is dropped rather than repaired: the person reviews what is left,
/// and a guessed correction would look like something the input said.
///
/// If the service cannot be reached, is busy, or answers with something unusable, the
/// line reader answers instead and the notice says so. A brain dump never fails because
/// a network call did.
/// </remarks>
public sealed class AiTaskExtractor : ITaskExtractor
{
    public const string SourceName = "ai";

    public const int MinEstimate = 5;

    public const int MaxEstimate = 480;

    public const string ScannedNotice =
        "This PDF looks like a scanned image, which can't be read yet. Add classes by hand in Week.";

    /// <summary>How long a typed brain dump may take before the line reader answers instead.</summary>
    public static readonly TimeSpan TextTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Extra time when PDFs are attached: a timetable takes longer to read than a list.</summary>
    public static readonly TimeSpan AttachmentAllowance = TimeSpan.FromSeconds(60);

    private const int MaxTasks = 100;
    private const int MaxEvents = 60;
    private const int MaxTitle = 200;
    private const int MaxNotes = 1000;

    private readonly AiIntakeStore _store;
    private readonly ITaskExtractor _fallback;
    private readonly IPersonalClock _clock;
    private readonly HttpClient _http;
    private readonly int _maxRetries;
    private readonly TimeSpan? _timeLimit;
    private readonly ILogger _logger;

    /// <param name="store">The provider, model and key. Nothing stored, no AI reading.</param>
    /// <param name="fallback">What answers when the model cannot: the line reader.</param>
    /// <param name="clock">Today's date, so "due Friday" becomes a date.</param>
    /// <param name="http">Shared, so connections are reused. Tests hand in a fake handler.</param>
    /// <param name="maxRetries">Anthropic's SDK retries on 5xx, inside the same time limit. Groq is not retried.</param>
    /// <param name="timeLimit">Replaces the usual limits. For tests, which cannot wait 30 seconds.</param>
    public AiTaskExtractor(
        AiIntakeStore store,
        ITaskExtractor fallback,
        IPersonalClock clock,
        HttpClient http,
        int maxRetries = 1,
        ILogger<AiTaskExtractor>? logger = null,
        TimeSpan? timeLimit = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _maxRetries = maxRetries;
        _timeLimit = timeLimit;
        _logger = logger ?? (ILogger)NullLogger.Instance;
    }

    /// <summary>Only once a provider and key are stored. Until then the line reader takes the request.</summary>
    public bool CanRead(IntakeRequest request) => _store.Read() is not null;

    public async Task<IntakeResult> ExtractAsync(IntakeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_store.Read() is not { } config) return await _fallback.ExtractAsync(request, cancellationToken).ConfigureAwait(false);

        var notices = new List<string>();
        var groq = config.Provider == AiProviders.Groq;

        // Groq reads text only, so the PDFs are read here and their text goes in the
        // prompt. Anthropic gets the files themselves.
        var documents = groq ? ReadPdfs(request.Attachments, notices) : [];
        if (groq && string.IsNullOrWhiteSpace(request.Text) && documents.Count == 0)
        {
            // Nothing left to send: every file was a scan or would not open.
            return new IntakeResult(SourceName, [], [], Join(notices));
        }

        var limit = _timeLimit ?? TextTimeout + (request.Attachments.Count > 0 ? AttachmentAllowance : TimeSpan.Zero);
        var call = new AiCall(
            config.Model,
            config.ApiKey,
            Prompt(request.Text, documents),
            groq ? [] : request.Attachments,
            Careful: request.Attachments.Count > 0);

        IAiProvider provider = groq ? new GroqProvider(_http) : new AnthropicProvider(_http, _maxRetries, limit);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(limit);

        ProviderReply reply;
        try
        {
            reply = await provider.ReadAsync(call, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("AI intake ({Provider}) took longer than {Seconds}s; reading lines instead.",
                config.Provider, limit.TotalSeconds);
            return await FallBackAsync(request, "AI reading took too long", cancellationToken).ConfigureAwait(false);
        }

        if (reply.Failure is { } failure)
        {
            // The kind of failure only, never a body, which could quote the brain dump.
            _logger.LogWarning("AI intake ({Provider}) failed: {Failure}; reading lines instead.", config.Provider, failure);
            return await FallBackAsync(request, Why(failure), cancellationToken).ConfigureAwait(false);
        }

        if (!TryReadDrafts(reply.Json!, out var tasks, out var events, out var dropped))
        {
            _logger.LogWarning("AI intake ({Provider}) answered in a shape that could not be read; reading lines instead.",
                config.Provider);
            return await FallBackAsync(request, Why(AiFailure.Unusable), cancellationToken).ConfigureAwait(false);
        }

        if (dropped == 1) notices.Add("One item could not be read cleanly and was left out.");
        else if (dropped > 1) notices.Add($"{dropped} items could not be read cleanly and were left out.");

        return new IntakeResult(SourceName, tasks, events, Join(notices));
    }

    private static string Why(AiFailure failure) => failure switch
    {
        AiFailure.KeyRefused => "The AI key was refused (check it in settings)",
        AiFailure.Busy => "AI reading is busy right now",
        AiFailure.Unfinished or AiFailure.Unusable => "AI reading gave an answer that could not be used",
        _ => "AI reading is not available right now"
    };

    /// <summary>The line reader's answer, with a notice that says why it answered.</summary>
    private async Task<IntakeResult> FallBackAsync(IntakeRequest request, string why, CancellationToken cancellationToken)
    {
        var lines = await _fallback.ExtractAsync(request, cancellationToken).ConfigureAwait(false);

        var notice = why + ", so each line became a task.";
        if (why.StartsWith("AI reading is busy", StringComparison.Ordinal)) notice += " Try again in a minute.";
        if (request.Attachments.Count > 0) notice += " The attached PDFs were not read.";

        return lines with { Notice = notice };
    }

    /// <summary>The text of each PDF worth sending; a notice for each that is not.</summary>
    private static List<PdfTextResult> ReadPdfs(IReadOnlyList<IntakeAttachment> attachments, List<string> notices)
    {
        var documents = new List<PdfTextResult>();
        foreach (var attachment in attachments)
        {
            var result = PdfText.Extract(attachment);
            if (result.Unreadable)
            {
                notices.Add($"\"{attachment.Name}\" could not be opened as a PDF.");
            }
            else if (result.LooksScanned)
            {
                if (!notices.Contains(ScannedNotice)) notices.Add(ScannedNotice);
            }
            else
            {
                if (result.Truncated) notices.Add($"Only the first part of \"{attachment.Name}\" was read.");
                documents.Add(result);
            }
        }

        return documents;
    }

    private string Prompt(string text, IReadOnlyList<PdfTextResult> documents)
    {
        var now = (_clock.TryGetNowUtc() ?? DateTimeOffset.UnixEpoch).ToLocalTime();
        var today = DateOnly.FromDateTime(now.DateTime);

        var prompt = new StringBuilder()
            .Append("Today is ")
            .Append(today.ToString("dddd yyyy-MM-dd", CultureInfo.InvariantCulture))
            .Append(".\n\n");

        foreach (var document in documents)
        {
            prompt.Append("<document name=\"").Append(document.Name.Replace("\"", "'", StringComparison.Ordinal)).Append("\">\n")
                .Append(document.Text)
                .Append("\n</document>\n\n");
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            prompt.Append("No typed text: read the attached documents.");
        }
        else
        {
            prompt.Append("<brain_dump>\n").Append(text.Trim()).Append("\n</brain_dump>");
        }

        return prompt.ToString();
    }

    private static string? Join(List<string> notices) => notices.Count == 0 ? null : string.Join(" ", notices);

    /// <summary>Parses the reply and keeps only the drafts that pass every check.</summary>
    /// <returns>False when the reply is not the expected shape at all.</returns>
    internal static bool TryReadDrafts(
        string reply,
        out List<TaskDraft> tasks,
        out List<EventDraft> events,
        out int dropped)
    {
        tasks = [];
        events = [];
        dropped = 0;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(reply);
        }
        catch (JsonException)
        {
            return false;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("tasks", out var taskArray) || taskArray.ValueKind != JsonValueKind.Array
                || !root.TryGetProperty("events", out var eventArray) || eventArray.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            foreach (var item in taskArray.EnumerateArray())
            {
                if (tasks.Count < MaxTasks && ReadTask(item) is { } task) tasks.Add(task);
                else dropped++;
            }

            foreach (var item in eventArray.EnumerateArray())
            {
                if (events.Count < MaxEvents && ReadEvent(item) is { } recurring) events.Add(recurring);
                else dropped++;
            }
        }

        return true;
    }

    private static TaskDraft? ReadTask(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        if (Text(item, "title") is not { } title || title.Length > MaxTitle) return null;

        int? estimate = null;
        if (item.TryGetProperty("estimateMinutes", out var minutes) && minutes.ValueKind != JsonValueKind.Null)
        {
            if (minutes.ValueKind != JsonValueKind.Number || !minutes.TryGetInt32(out var value)) return null;
            if (value is < MinEstimate or > MaxEstimate) return null;
            estimate = value;
        }

        DateOnly? due = null;
        if (Text(item, "dueDate") is { } dueText)
        {
            if (!DateOnly.TryParseExact(dueText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                return null;
            }

            due = parsed;
        }

        return new TaskDraft(title, estimate, Notes(item), due);
    }

    private static EventDraft? ReadEvent(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        if (Text(item, "title") is not { } title || title.Length > MaxTitle) return null;

        if (Text(item, "day") is not { } dayText
            || int.TryParse(dayText, out _)
            || !Enum.TryParse<DayOfWeek>(dayText, ignoreCase: true, out var day)
            || !Enum.IsDefined(day))
        {
            return null;
        }

        if (!TryTime(Text(item, "start"), out var start) || !TryTime(Text(item, "end"), out var end) || end <= start)
        {
            return null;
        }

        return new EventDraft(title, day, start, end, Notes(item));
    }

    private static string? Notes(JsonElement item)
    {
        var notes = Text(item, "notes");
        return notes is { Length: > MaxNotes } ? notes[..MaxNotes].TrimEnd() : notes;
    }

    /// <summary>A trimmed, non-empty string property, or null.</summary>
    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
        && value.GetString()?.Trim() is { Length: > 0 } text
            ? text
            : null;

    private static bool TryTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value ?? "", "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
