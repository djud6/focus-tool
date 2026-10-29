using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FocusTool.Personal.Ai;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace FocusTool.Personal.Tests;

/// <summary>Shared pieces for the AI intake tests: a fake service, a fixed day, PDFs.</summary>
internal static class AiFakes
{
    /// <summary>A Thursday, at noon UTC, so it is the same date in almost every timezone.</summary>
    public static readonly DateTimeOffset Thursday = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    public const string GroqKey = "gsk_test_0123456789";

    public const string AnthropicKey = "sk-ant-test-0123456789";

    public const string GoodDrafts =
        """
        {
          "tasks": [
            { "title": "Essay intro", "estimateMinutes": 50, "dueDate": "2026-10-30", "notes": "HIST201" },
            { "title": "Laundry", "estimateMinutes": null, "dueDate": null, "notes": null }
          ],
          "events": [
            { "title": "COMP1001 Lecture", "day": "monday", "start": "09:00", "end": "11:00", "notes": "Room 2.14" }
          ]
        }
        """;

    public static HttpResponseMessage GroqReply(string content, string finishReason = "stop") => Json(new JsonObject
    {
        ["id"] = "chatcmpl-1",
        ["object"] = "chat.completion",
        ["model"] = AiProviders.GroqDefaultModel,
        ["choices"] = new JsonArray(new JsonObject
        {
            ["index"] = 0,
            ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content },
            ["finish_reason"] = finishReason
        })
    });

    public static HttpResponseMessage AnthropicReply(string text, string stopReason = "end_turn") => Json(new JsonObject
    {
        ["id"] = "msg_01",
        ["type"] = "message",
        ["role"] = "assistant",
        ["model"] = AiProviders.AnthropicDefaultModel,
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        ["stop_reason"] = stopReason,
        ["stop_sequence"] = null,
        ["usage"] = new JsonObject { ["input_tokens"] = 10, ["output_tokens"] = 10 }
    });

    public static HttpResponseMessage Status(HttpStatusCode status) => new(status)
    {
        Content = new StringContent("""{"error":{"type":"error","message":"no"}}""", Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Json(JsonObject body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
    };

    /// <summary>A one-page PDF with each line of text at its own height, columns at the given x.</summary>
    public static byte[] Pdf(params (double X, double Y, string Text)[] words)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(595, 842);
        foreach (var (x, y, text) in words) page.AddText(text, 11, new PdfPoint(x, y), font);
        return builder.Build();
    }

    /// <summary>A page with no text on it: what a scanned timetable looks like to a text reader.</summary>
    public static byte[] ImageOnlyPdf()
    {
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(595, 842);
        page.DrawRectangle(new PdfPoint(50, 50), 400, 300);
        return builder.Build();
    }

    public static IntakeAttachment Attachment(byte[] content, string name = "timetable.pdf") =>
        new(name, "application/pdf", content);
}

internal sealed class FixedClock(DateTimeOffset now) : IPersonalClock
{
    public DateTimeOffset? TryGetNowUtc() => now;
}

/// <summary>Answers every request with what the test says, and keeps what was sent.</summary>
internal sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer)
    : HttpMessageHandler
{
    public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : this((r, _) => Task.FromResult(answer(r)))
    {
    }

    public List<(HttpRequestMessage Request, string Body)> Sent { get; } = [];

    public JsonNode LastBody => JsonNode.Parse(Sent[^1].Body)!;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Sent.Add((request, body));
        return await answer(request, cancellationToken);
    }
}

public sealed class AiIntakeStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ai-intake-store-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_directory, AiIntakeStore.FileName);

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void NothingStoredReadsAsOff()
    {
        var store = new AiIntakeStore(FilePath);

        Assert.Null(store.Read());
        Assert.Equal(AiIntakeState.Off, store.State);
    }

    [Fact]
    public void AKeyRoundTripsWithItsProviderAndTheDefaultModel()
    {
        var store = new AiIntakeStore(FilePath);

        store.Configure(AiProviders.Groq, AiFakes.GroqKey, model: null);

        Assert.Equal(new AiIntakeConfig(AiProviders.Groq, AiProviders.GroqDefaultModel, AiFakes.GroqKey), store.Read());
        Assert.Equal(new AiIntakeState(true, AiProviders.Groq, AiProviders.GroqDefaultModel), store.State);
    }

    [Fact]
    public void AChosenModelIsKeptAndReplacingTheSettingsReplacesAllOfThem()
    {
        var store = new AiIntakeStore(FilePath);

        store.Configure(AiProviders.Groq, AiFakes.GroqKey, "llama-3.3-70b-versatile");
        Assert.Equal("llama-3.3-70b-versatile", store.Read()!.Model);

        store.Configure(AiProviders.Anthropic, AiFakes.AnthropicKey, null);
        Assert.Equal(new AiIntakeConfig(AiProviders.Anthropic, AiProviders.AnthropicDefaultModel, AiFakes.AnthropicKey), store.Read());
    }

    [Fact]
    public void TheKeyIsNotInTheFileAsPlainText()
    {
        new AiIntakeStore(FilePath).Configure(AiProviders.Groq, AiFakes.GroqKey, null);

        var file = File.ReadAllText(FilePath);
        Assert.DoesNotContain(AiFakes.GroqKey, file);
        Assert.DoesNotContain("0123456789", file);
        Assert.Contains(AiProviders.Groq, file);
    }

    [Fact]
    public void TheFileIsClosedToOrdinaryAccounts()
    {
        new AiIntakeStore(FilePath).Configure(AiProviders.Groq, AiFakes.GroqKey, null);

        var security = new FileInfo(FilePath).GetAccessControl();
        Assert.True(security.AreAccessRulesProtected);

        var allowed = security.GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Select(r => (SecurityIdentifier)r.IdentityReference)
            .ToList();

        Assert.DoesNotContain(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), allowed);
        Assert.DoesNotContain(new SecurityIdentifier(WellKnownSidType.WorldSid, null), allowed);
        Assert.DoesNotContain(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), allowed);
        Assert.Contains(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), allowed);
    }

    [Fact]
    public void ClearingTurnsItOffAndClearingNothingIsFine()
    {
        var store = new AiIntakeStore(FilePath);
        store.Configure(AiProviders.Groq, AiFakes.GroqKey, null);

        store.Clear();
        store.Clear();

        Assert.False(File.Exists(FilePath));
        Assert.Equal(AiIntakeState.Off, store.State);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"Provider":"groq","Model":null,"ProtectedKey":"AAAA"}""")]
    [InlineData("""{"Provider":"openai","Model":null,"ProtectedKey":"AAAA"}""")]
    public void ADamagedFileReadsAsOff(string content)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, content);

        Assert.Null(new AiIntakeStore(FilePath).Read());
    }
}

public sealed class AiTaskExtractorTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ai-extractor-" + Guid.NewGuid().ToString("N"));
    private readonly AiIntakeStore _store;

    public AiTaskExtractorTests() => _store = new AiIntakeStore(Path.Combine(_directory, AiIntakeStore.FileName));

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
    }

    private AiTaskExtractor Extractor(FakeHandler handler, TimeSpan? timeLimit = null) =>
        new(_store, new LineTaskExtractor(), new FixedClock(AiFakes.Thursday), new HttpClient(handler),
            maxRetries: 0, timeLimit: timeLimit);

    private void UseGroq(string? model = null) => _store.Configure(AiProviders.Groq, AiFakes.GroqKey, model);

    private void UseAnthropic() => _store.Configure(AiProviders.Anthropic, AiFakes.AnthropicKey, null);

    private void Use(string provider)
    {
        if (provider == AiProviders.Groq) UseGroq();
        else UseAnthropic();
    }

    private static HttpResponseMessage Reply(string provider, string json) =>
        provider == AiProviders.Groq ? AiFakes.GroqReply(json) : AiFakes.AnthropicReply(json);

    private static IntakeRequest Text(string text) => new(text, []);

    [Fact]
    public void WithNoKeyItCannotRead()
    {
        var extractor = Extractor(new FakeHandler(_ => throw new InvalidOperationException("no call expected")));

        Assert.False(extractor.CanRead(Text("Essay 50m")));
    }

    [Theory]
    [InlineData(AiProviders.Groq)]
    [InlineData(AiProviders.Anthropic)]
    public async Task ItReadsTasksWithDueDatesAndWeeklyEvents(string provider)
    {
        Use(provider);
        var extractor = Extractor(new FakeHandler(_ => Reply(provider, AiFakes.GoodDrafts)));

        Assert.True(extractor.CanRead(Text("anything")));
        var result = await extractor.ExtractAsync(Text("essay intro due tomorrow, laundry, COMP1001 mondays 9-11"));

        Assert.Equal(AiTaskExtractor.SourceName, result.Source);
        Assert.Null(result.Notice);
        Assert.Equal(
            [new TaskDraft("Essay intro", 50, "HIST201", new DateOnly(2026, 10, 30)), new TaskDraft("Laundry", null)],
            result.Tasks);
        Assert.Equal(
            new EventDraft("COMP1001 Lecture", DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(11, 0), "Room 2.14"),
            Assert.Single(result.Events));
    }

    [Fact]
    public async Task GroqGetsTheKeyAsABearerTokenAndTheSchemaStrictly()
    {
        UseGroq();
        var handler = new FakeHandler(_ => AiFakes.GroqReply(AiFakes.GoodDrafts));

        await Extractor(handler).ExtractAsync(Text("Essay due friday"));

        var (request, _) = Assert.Single(handler.Sent);
        Assert.Equal("https://api.groq.com/openai/v1/chat/completions", request.RequestUri!.ToString());
        Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
        Assert.Equal(AiFakes.GroqKey, request.Headers.Authorization.Parameter);

        var body = handler.LastBody;
        Assert.Equal(AiProviders.GroqDefaultModel, (string)body["model"]!);
        Assert.Equal("json_schema", (string)body["response_format"]!["type"]!);
        Assert.True((bool)body["response_format"]!["json_schema"]!["strict"]!);
        Assert.Equal("low", (string)body["reasoning_effort"]!);

        // Today's date and weekday, so "due friday" can become a date.
        var user = (string)body["messages"]![1]!["content"]!;
        Assert.Contains("Thursday 2026-10-29", user);
        Assert.Contains("Essay due friday", user);
        Assert.DoesNotContain(AiFakes.GroqKey, handler.Sent[0].Body);
    }

    [Fact]
    public async Task AGroqModelWithoutStrictSchemasGetsJsonModeAndTheSchemaInItsInstructions()
    {
        UseGroq("llama-3.3-70b-versatile");
        var handler = new FakeHandler(_ => AiFakes.GroqReply(AiFakes.GoodDrafts));

        var result = await Extractor(handler).ExtractAsync(Text("Essay"));

        var body = handler.LastBody;
        Assert.Equal("llama-3.3-70b-versatile", (string)body["model"]!);
        Assert.Equal("json_object", (string)body["response_format"]!["type"]!);
        Assert.Null(body["reasoning_effort"]);
        Assert.Contains("\"additionalProperties\":false", (string)body["messages"]![0]!["content"]!);
        Assert.Equal(AiTaskExtractor.SourceName, result.Source);
    }

    [Fact]
    public async Task AnthropicGetsTheModelTheKeyAndStructuredOutputs()
    {
        UseAnthropic();
        var handler = new FakeHandler(_ => AiFakes.AnthropicReply(AiFakes.GoodDrafts));

        await Extractor(handler).ExtractAsync(Text("Essay due friday"));

        var (request, _) = Assert.Single(handler.Sent);
        Assert.Equal("/v1/messages", request.RequestUri!.AbsolutePath);
        // The SDK sends an API key as a bearer token (ClientOptions.ApiKey).
        Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
        Assert.Equal(AiFakes.AnthropicKey, request.Headers.Authorization.Parameter);

        var body = handler.LastBody;
        Assert.Equal("claude-haiku-5-5", (string)body["model"]!);
        Assert.Equal("json_schema", (string)body["output_config"]!["format"]!["type"]!);
        Assert.Equal("low", (string)body["output_config"]!["effort"]!);
        Assert.Contains("Thursday 2026-10-29", body["messages"]![0]!["content"]!.ToJsonString());
    }

    [Fact]
    public async Task AnthropicGetsThePdfItselfEvenAScannedOne()
    {
        UseAnthropic();
        var handler = new FakeHandler(_ => AiFakes.AnthropicReply(AiFakes.GoodDrafts));
        var pdf = AiFakes.ImageOnlyPdf();

        var result = await Extractor(handler).ExtractAsync(new IntakeRequest("", [AiFakes.Attachment(pdf)]));

        var content = handler.LastBody["messages"]![0]!["content"]!.AsArray();
        Assert.Equal("document", (string)content[0]!["type"]!);
        Assert.Equal("application/pdf", (string)content[0]!["source"]!["media_type"]!);
        Assert.Equal(Convert.ToBase64String(pdf), (string)content[0]!["source"]!["data"]!);
        Assert.Equal("text", (string)content[1]!["type"]!);
        Assert.Equal("medium", (string)handler.LastBody["output_config"]!["effort"]!);
        Assert.Null(result.Notice);
    }

    [Fact]
    public async Task GroqGetsTheTextOfThePdfLineByLine()
    {
        UseGroq();
        var handler = new FakeHandler(_ => AiFakes.GroqReply(AiFakes.GoodDrafts));
        var pdf = AiFakes.Pdf(
            (50, 800, "Monday"), (200, 800, "09:00-11:00"), (350, 800, "COMP1001"),
            (50, 780, "Tuesday"), (200, 780, "14:00-15:00"), (350, 780, "MATH1002"));

        var result = await Extractor(handler).ExtractAsync(new IntakeRequest("", [AiFakes.Attachment(pdf)]));

        var user = (string)handler.LastBody["messages"]![1]!["content"]!;
        Assert.Contains("<document name=\"timetable.pdf\">", user);
        Assert.Contains("Monday | 09:00-11:00 | COMP1001\nTuesday | 14:00-15:00 | MATH1002", user);
        Assert.Equal("medium", (string)handler.LastBody["reasoning_effort"]!);
        Assert.Equal(AiTaskExtractor.SourceName, result.Source);
        Assert.Null(result.Notice);
    }

    [Fact]
    public async Task AScannedPdfAloneIsNotSentToGroqAndSaysSo()
    {
        UseGroq();
        var handler = new FakeHandler(_ => throw new InvalidOperationException("no call expected"));

        var result = await Extractor(handler).ExtractAsync(new IntakeRequest("", [AiFakes.Attachment(AiFakes.ImageOnlyPdf())]));

        Assert.Empty(handler.Sent);
        Assert.Empty(result.Tasks);
        Assert.Empty(result.Events);
        Assert.Equal(AiTaskExtractor.ScannedNotice, result.Notice);
    }

    [Fact]
    public async Task AScannedPdfWithTextStillReadsTheTextAndSaysWhatWasLeftOut()
    {
        UseGroq();
        var handler = new FakeHandler(_ => AiFakes.GroqReply(AiFakes.GoodDrafts));

        var result = await Extractor(handler).ExtractAsync(
            new IntakeRequest("Essay 50m", [AiFakes.Attachment(AiFakes.ImageOnlyPdf())]));

        Assert.Single(handler.Sent);
        Assert.DoesNotContain("<document", (string)handler.LastBody["messages"]![1]!["content"]!);
        Assert.Equal(2, result.Tasks.Count);
        Assert.Equal(AiTaskExtractor.ScannedNotice, result.Notice);
    }

    [Fact]
    public async Task AFileThatIsNotReallyAPdfIsNamedInTheNotice()
    {
        UseGroq();
        var handler = new FakeHandler(_ => AiFakes.GroqReply(AiFakes.GoodDrafts));

        var result = await Extractor(handler).ExtractAsync(
            new IntakeRequest("Essay", [AiFakes.Attachment("%PDF-garbage"u8.ToArray(), "broken.pdf")]));

        Assert.Equal("\"broken.pdf\" could not be opened as a PDF.", result.Notice);
    }

    [Theory]
    [InlineData(AiProviders.Groq)]
    [InlineData(AiProviders.Anthropic)]
    public async Task InvalidDraftsAreDroppedAndCounted(string provider)
    {
        Use(provider);
        const string reply =
            """
            {
              "tasks": [
                { "title": "Fine", "estimateMinutes": 25, "dueDate": null, "notes": null },
                { "title": "Too short", "estimateMinutes": 3, "dueDate": null, "notes": null },
                { "title": "Too long", "estimateMinutes": 600, "dueDate": null, "notes": null },
                { "title": "Bad date", "estimateMinutes": 30, "dueDate": "2026-02-31", "notes": null },
                { "title": "Not ISO", "estimateMinutes": 30, "dueDate": "31/10/2026", "notes": null },
                { "title": "  ", "estimateMinutes": 30, "dueDate": null, "notes": null }
              ],
              "events": [
                { "title": "Lab", "day": "friday", "start": "14:00", "end": "16:00", "notes": null },
                { "title": "Backwards", "day": "friday", "start": "16:00", "end": "14:00", "notes": null },
                { "title": "Late", "day": "friday", "start": "23:00", "end": "25:00", "notes": null },
                { "title": "Not a day", "day": "funday", "start": "09:00", "end": "10:00", "notes": null },
                { "title": "Number day", "day": "3", "start": "09:00", "end": "10:00", "notes": null },
                { "title": "Loose time", "day": "monday", "start": "9am", "end": "10am", "notes": null }
              ]
            }
            """;
        var extractor = Extractor(new FakeHandler(_ => Reply(provider, reply)));

        var result = await extractor.ExtractAsync(Text("anything"));

        Assert.Equal(["Fine"], result.Tasks.Select(t => t.Title));
        Assert.Equal(["Lab"], result.Events.Select(e => e.Title));
        Assert.Equal("10 items could not be read cleanly and were left out.", result.Notice);
    }

    [Theory]
    [InlineData(AiProviders.Groq, HttpStatusCode.InternalServerError, "AI reading is not available right now, so each line became a task.")]
    [InlineData(AiProviders.Anthropic, HttpStatusCode.InternalServerError, "AI reading is not available right now, so each line became a task.")]
    [InlineData(AiProviders.Groq, HttpStatusCode.TooManyRequests, "AI reading is busy right now, so each line became a task. Try again in a minute.")]
    [InlineData(AiProviders.Anthropic, HttpStatusCode.TooManyRequests, "AI reading is busy right now, so each line became a task. Try again in a minute.")]
    [InlineData(AiProviders.Groq, HttpStatusCode.Unauthorized, "The AI key was refused (check it in settings), so each line became a task.")]
    [InlineData(AiProviders.Anthropic, HttpStatusCode.Unauthorized, "The AI key was refused (check it in settings), so each line became a task.")]
    [InlineData(AiProviders.Groq, HttpStatusCode.BadRequest, "AI reading gave an answer that could not be used, so each line became a task.")]
    public async Task AFailedCallFallsBackToTheLineReaderAndSaysWhy(string provider, HttpStatusCode status, string notice)
    {
        Use(provider);
        var extractor = Extractor(new FakeHandler(_ => AiFakes.Status(status)));

        var result = await extractor.ExtractAsync(Text("Essay 50m\nLaundry"));

        Assert.Equal(LineTaskExtractor.SourceName, result.Source);
        Assert.Equal(["Essay", "Laundry"], result.Tasks.Select(t => t.Title));
        Assert.Equal(notice, result.Notice);
    }

    [Theory]
    [InlineData(AiProviders.Groq)]
    [InlineData(AiProviders.Anthropic)]
    public async Task ANetworkFailureFallsBack(string provider)
    {
        Use(provider);
        var extractor = Extractor(new FakeHandler(_ => throw new HttpRequestException("no route")));

        var result = await extractor.ExtractAsync(Text("Essay"));

        Assert.Equal(LineTaskExtractor.SourceName, result.Source);
        Assert.Equal("AI reading is not available right now, so each line became a task.", result.Notice);
    }

    [Theory]
    [InlineData(AiProviders.Groq, "not json at all")]
    [InlineData(AiProviders.Anthropic, "not json at all")]
    [InlineData(AiProviders.Groq, """{"tasks": "nope", "events": []}""")]
    [InlineData(AiProviders.Anthropic, """{"tasks": []}""")]
    public async Task AnAnswerInTheWrongShapeFallsBack(string provider, string reply)
    {
        Use(provider);
        var extractor = Extractor(new FakeHandler(_ => Reply(provider, reply)));

        var result = await extractor.ExtractAsync(Text("Essay"));

        Assert.Equal(LineTaskExtractor.SourceName, result.Source);
        Assert.Equal("AI reading gave an answer that could not be used, so each line became a task.", result.Notice);
    }

    [Fact]
    public async Task AnUnfinishedAnswerFallsBack()
    {
        UseGroq();
        var groq = await Extractor(new FakeHandler(_ => AiFakes.GroqReply("{\"tasks\":[", "length"))).ExtractAsync(Text("Essay"));

        UseAnthropic();
        var claude = await Extractor(new FakeHandler(_ => AiFakes.AnthropicReply("", "refusal"))).ExtractAsync(Text("Essay"));

        Assert.Equal(LineTaskExtractor.SourceName, groq.Source);
        Assert.Equal(LineTaskExtractor.SourceName, claude.Source);
    }

    [Theory]
    [InlineData(AiProviders.Groq)]
    [InlineData(AiProviders.Anthropic)]
    public async Task ASlowAnswerFallsBack(string provider)
    {
        Use(provider);
        var handler = new FakeHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
            return Reply(provider, AiFakes.GoodDrafts);
        });

        var result = await Extractor(handler, TimeSpan.FromMilliseconds(200)).ExtractAsync(Text("Essay"));

        Assert.Equal(LineTaskExtractor.SourceName, result.Source);
        Assert.Equal("AI reading took too long, so each line became a task.", result.Notice);
    }

    [Fact]
    public async Task CancellingTheRequestCancelsRatherThanFallingBack()
    {
        UseGroq();
        using var cancel = new CancellationTokenSource();
        var handler = new FakeHandler(async (_, _) =>
        {
            await cancel.CancelAsync();
            cancel.Token.ThrowIfCancellationRequested();
            return AiFakes.GroqReply(AiFakes.GoodDrafts);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Extractor(handler).ExtractAsync(Text("Essay"), cancel.Token));
    }

    [Fact]
    public async Task AFailureWithPdfsSaysTheyWereNotRead()
    {
        UseAnthropic();
        var extractor = Extractor(new FakeHandler(_ => AiFakes.Status(HttpStatusCode.ServiceUnavailable)));

        var result = await extractor.ExtractAsync(new IntakeRequest("Essay", [AiFakes.Attachment(AiFakes.ImageOnlyPdf())]));

        Assert.Equal(
            "AI reading is not available right now, so each line became a task. The attached PDFs were not read.",
            result.Notice);
    }
}

public class PdfTextTests
{
    [Fact]
    public void WordsAreReadBackInPrintedLinesWithColumnsMarked()
    {
        var pdf = AiFakes.Pdf(
            (350, 700, "Room 2.14"), (50, 700, "Wednesday"), (200, 700, "10:00"),
            (50, 720, "Week 1 timetable"));

        var result = PdfText.Extract(AiFakes.Attachment(pdf));

        Assert.False(result.LooksScanned);
        Assert.False(result.Unreadable);
        Assert.Equal("Week 1 timetable\nWednesday | 10:00 | Room 2.14", result.Text);
    }

    [Fact]
    public void APageWithNoTextLooksScanned()
    {
        var result = PdfText.Extract(AiFakes.Attachment(AiFakes.ImageOnlyPdf()));

        Assert.True(result.LooksScanned);
        Assert.Equal("", result.Text);
    }

    [Fact]
    public void AFileThatWillNotOpenIsUnreadable()
    {
        var result = PdfText.Extract(AiFakes.Attachment(Encoding.ASCII.GetBytes("%PDF-1.7 nothing else")));

        Assert.True(result.Unreadable);
    }
}
