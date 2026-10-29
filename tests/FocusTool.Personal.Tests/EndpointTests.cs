using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using FocusTool.Api.Personal;
using FocusTool.Contracts.Insight;
using FocusTool.Insight;
using FocusTool.Personal.Ai;
using FocusTool.Personal.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FocusTool.Personal.Tests;

/// <summary>
/// The task and intake routes over real HTTP, on Kestrel at a random loopback port.
/// </summary>
/// <remarks>
/// Real Kestrel rather than a test server, because two of the things checked here only
/// exist on the wire: telling an absent dueDate from an empty one, and the request body
/// limit, which Kestrel enforces and a test server does not.
/// </remarks>
public sealed class EndpointTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "endpoint-tests-" + Guid.NewGuid().ToString("N"));
    private WebApplication _app = null!;
    private HttpClient _http = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_directory);

        var personal = new PersonalDatabase(Path.Combine(_directory, "personal.db"));
        await personal.InitialiseAsync();
        var insight = new InsightDatabase(Path.Combine(_directory, "insight.db"));
        await insight.InitialiseAsync();

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        builder.Services.AddSingleton<ITaskStore>(new SqliteTaskStore(personal));
        builder.Services.AddSingleton<IRecurringEventStore>(new SqliteRecurringEventStore(personal));
        builder.Services.AddSingleton<ICalendarStore>(new SqliteCalendarStore(personal));
        builder.Services.AddSingleton<IPlanStore>(new SqlitePlanStore(personal));
        builder.Services.AddSingleton<IPomodoroStore>(new SqlitePomodoroStore(personal));
        builder.Services.AddSingleton<IInsightSink>(new SqliteInsightSink(insight));
        builder.Services.AddSingleton<IPersonalClock>(new FixedClock(AiFakes.Thursday));
        builder.Services.AddSingleton<IAiIntakeSettings>(new AiIntakeStore(Path.Combine(_directory, AiIntakeStore.FileName)));
        builder.Services.AddSingleton<ITaskExtractor, LineTaskExtractor>();

        _app = builder.Build();
        _app.MapPersonalEndpoints();
        _app.MapPlanningEndpoints();
        await _app.StartAsync();

        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _http = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromMinutes(2) };
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
    }

    private async Task<JsonNode> Json(HttpResponseMessage response, HttpStatusCode expected)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {text}");
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private Task<HttpResponseMessage> Send(HttpMethod method, string path, string json) =>
        _http.SendAsync(new HttpRequestMessage(method, path) { Content = new StringContent(json, Encoding.UTF8, "application/json") });

    private static string Pdf(int size = 32)
    {
        var bytes = new byte[size];
        "%PDF-1.7"u8.CopyTo(bytes);
        return Convert.ToBase64String(bytes);
    }

    // ── Tasks: dueDate ────────────────────────────────────────────────────────

    [Fact]
    public async Task ATaskIsCreatedWithADueDateAndReadBackWithIt()
    {
        var created = await Json(await Send(HttpMethod.Post, "/api/tasks",
            """{"date":"2026-10-29","title":"Essay","dueDate":"2026-11-06"}"""), HttpStatusCode.Created);

        Assert.Equal("2026-11-06", (string)created["dueDate"]!);

        var listed = await Json(await _http.GetAsync("/api/tasks?date=2026-10-29"), HttpStatusCode.OK);
        Assert.Equal("2026-11-06", (string)listed[0]!["dueDate"]!);
    }

    [Fact]
    public async Task ATaskWithoutADueDateSaysNullRatherThanLeavingItOut()
    {
        var created = await Json(await Send(HttpMethod.Post, "/api/tasks",
            """{"date":"2026-10-29","title":"Laundry"}"""), HttpStatusCode.Created);

        Assert.True(created.AsObject().ContainsKey("dueDate"));
        Assert.Null(created["dueDate"]);
    }

    [Fact]
    public async Task PatchingKeepsClearsOrSetsTheDueDate()
    {
        var created = await Json(await Send(HttpMethod.Post, "/api/tasks",
            """{"date":"2026-10-29","title":"Essay","dueDate":"2026-11-06"}"""), HttpStatusCode.Created);
        var path = $"/api/tasks/{(string)created["id"]!}";

        var kept = await Json(await Send(HttpMethod.Patch, path, """{"title":"Essay draft"}"""), HttpStatusCode.OK);
        Assert.Equal("2026-11-06", (string)kept["dueDate"]!);

        var keptByNull = await Json(await Send(HttpMethod.Patch, path, """{"dueDate":null}"""), HttpStatusCode.OK);
        Assert.Equal("2026-11-06", (string)keptByNull["dueDate"]!);

        var moved = await Json(await Send(HttpMethod.Patch, path, """{"dueDate":"2026-11-13"}"""), HttpStatusCode.OK);
        Assert.Equal("2026-11-13", (string)moved["dueDate"]!);

        var cleared = await Json(await Send(HttpMethod.Patch, path, """{"dueDate":""}"""), HttpStatusCode.OK);
        Assert.Null(cleared["dueDate"]);
        Assert.Equal("Essay draft", (string)cleared["title"]!);
    }

    [Theory]
    [InlineData("13/11/2026")]
    [InlineData("2026-02-31")]
    [InlineData("friday")]
    public async Task ADueDateThatIsNotADateIsRefused(string value)
    {
        var created = await Json(await Send(HttpMethod.Post, "/api/tasks",
            """{"date":"2026-10-29","title":"Essay"}"""), HttpStatusCode.Created);

        var response = await Send(HttpMethod.Patch, $"/api/tasks/{(string)created["id"]!}", $$"""{"dueDate":"{{value}}"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ── Intake ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TextIsReadByTheLineReaderWithNoNotice()
    {
        var result = await Json(await Send(HttpMethod.Post, "/api/intake", """{"text":"Essay 50m\nLaundry"}"""), HttpStatusCode.OK);

        Assert.Equal("lines", (string)result["source"]!);
        Assert.True(result.AsObject().ContainsKey("notice"));
        Assert.Null(result["notice"]);
        Assert.Equal(50, (int)result["tasks"]![0]!["estimateMinutes"]!);
        Assert.True(result["tasks"]![0]!.AsObject().ContainsKey("dueDate"));
        Assert.Empty(result["events"]!.AsArray());
    }

    [Fact]
    public async Task APdfWithNoAiReadsTheTextAndSaysThePdfNeedsAi()
    {
        var result = await Json(await Send(HttpMethod.Post, "/api/intake",
            $$"""{"text":"Essay","attachments":[{"name":"timetable.pdf","mediaType":"application/pdf","dataBase64":"{{Pdf()}}"}]}"""),
            HttpStatusCode.OK);

        Assert.Equal("lines", (string)result["source"]!);
        Assert.Equal(LineTaskExtractor.AttachmentsNotRead, (string)result["notice"]!);
    }

    [Fact]
    public async Task APdfAloneWithNoTextIsAccepted()
    {
        var result = await Json(await Send(HttpMethod.Post, "/api/intake",
            $$"""{"text":"","attachments":[{"name":"t.pdf","mediaType":"application/pdf","dataBase64":"{{Pdf()}}"}]}"""),
            HttpStatusCode.OK);

        Assert.Empty(result["tasks"]!.AsArray());
    }

    [Theory]
    [InlineData("""{"text":"   "}""")]
    [InlineData("""{"text":"","attachments":[]}""")]
    [InlineData("""{"text":"x","attachments":[{"name":"a.png","mediaType":"image/png","dataBase64":"AAAA"}]}""")]
    [InlineData("""{"text":"x","attachments":[{"name":"a.pdf","mediaType":"application/pdf","dataBase64":"not base64!"}]}""")]
    [InlineData("""{"text":"x","attachments":[{"name":"a.pdf","mediaType":"application/pdf","dataBase64":"SGVsbG8gd29ybGQ="}]}""")]
    [InlineData("not json")]
    public async Task IntakeThatCannotBeReadIsRefused(string body)
    {
        var problem = await Json(await Send(HttpMethod.Post, "/api/intake", body), HttpStatusCode.BadRequest);

        Assert.Equal(400, (int)problem["status"]!);
        Assert.False(string.IsNullOrWhiteSpace((string)problem["title"]!));
    }

    [Fact]
    public async Task MoreThanThreeAttachmentsAreRefused()
    {
        var one = $$"""{"name":"t.pdf","mediaType":"application/pdf","dataBase64":"{{Pdf()}}"}""";
        var body = $$"""{"text":"x","attachments":[{{string.Join(",", Enumerable.Repeat(one, 4))}}]}""";

        await Json(await Send(HttpMethod.Post, "/api/intake", body), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AnAttachmentOverTenMegabytesIsTooLarge()
    {
        var body = $$"""{"text":"x","attachments":[{"name":"big.pdf","mediaType":"application/pdf","dataBase64":"{{Pdf(PlanningEndpoints.MaxAttachmentBytes + 1)}}"}]}""";

        var problem = await Json(await Send(HttpMethod.Post, "/api/intake", body), HttpStatusCode.RequestEntityTooLarge);

        Assert.Equal(413, (int)problem["status"]!);
    }

    [Fact]
    public async Task ThreeNearlyFullAttachmentsGetPastTheServersDefaultBodyLimit()
    {
        // About 40 MB of JSON: over Kestrel's 30 MB default, inside the intake route's limit.
        var one = $$"""{"name":"t.pdf","mediaType":"application/pdf","dataBase64":"{{Pdf(PlanningEndpoints.MaxAttachmentBytes - 1024)}}"}""";
        var body = $$"""{"text":"Essay","attachments":[{{one}},{{one}},{{one}}]}""";
        Assert.True(Encoding.UTF8.GetByteCount(body) > 30_000_000);

        var result = await Json(await Send(HttpMethod.Post, "/api/intake", body), HttpStatusCode.OK);

        Assert.Equal(["Essay"], result["tasks"]!.AsArray().Select(t => (string)t!["title"]!));
    }

    // ── AI settings ───────────────────────────────────────────────────────────

    [Fact]
    public async Task AiReadingStartsOff()
    {
        var status = await Json(await _http.GetAsync("/api/intake/ai"), HttpStatusCode.OK);

        Assert.False((bool)status["configured"]!);
        Assert.True(status.AsObject().ContainsKey("provider"));
        Assert.Null(status["provider"]);
        Assert.Null(status["model"]);
    }

    [Theory]
    [InlineData("groq", "sk-ant-abc")]
    [InlineData("anthropic", "gsk_abc")]
    [InlineData("groq", "")]
    [InlineData("openai", "sk-abc")]
    [InlineData(null, "gsk_abc")]
    [InlineData("groq", "gsk_ with space")]
    public async Task AKeyThatDoesNotMatchItsProviderIsRefused(string? provider, string key)
    {
        var body = new JsonObject { ["provider"] = provider, ["apiKey"] = key }.ToJsonString();

        await Json(await Send(HttpMethod.Put, "/api/intake/ai", body), HttpStatusCode.BadRequest);

        Assert.False((bool)(await Json(await _http.GetAsync("/api/intake/ai"), HttpStatusCode.OK))["configured"]!);
    }

    [Fact]
    public async Task AnUnlikelyModelNameIsRefused()
    {
        await Json(await Send(HttpMethod.Put, "/api/intake/ai",
            """{"provider":"groq","apiKey":"gsk_abc","model":"a model; drop table"}"""), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SettingAGroqKeyTurnsAiReadingOnWithTheDefaultModelAndNeverEchoesTheKey()
    {
        var response = await Send(HttpMethod.Put, "/api/intake/ai", $$"""{"provider":"groq","apiKey":"{{AiFakes.GroqKey}}"}""");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(AiFakes.GroqKey, text);

        var status = JsonNode.Parse(text)!;
        Assert.True((bool)status["configured"]!);
        Assert.Equal("groq", (string)status["provider"]!);
        Assert.Equal(AiProviders.GroqDefaultModel, (string)status["model"]!);

        var read = await _http.GetStringAsync("/api/intake/ai");
        Assert.DoesNotContain(AiFakes.GroqKey, read);
        Assert.Equal("groq", (string)JsonNode.Parse(read)!["provider"]!);
    }

    [Fact]
    public async Task AnAnthropicKeyCanCarryItsOwnModelAndDeletingTurnsItOff()
    {
        var status = await Json(await Send(HttpMethod.Put, "/api/intake/ai",
            $$"""{"provider":"Anthropic","apiKey":"{{AiFakes.AnthropicKey}}","model":"claude-sonnet-5-5"}"""), HttpStatusCode.OK);

        Assert.Equal("anthropic", (string)status["provider"]!);
        Assert.Equal("claude-sonnet-5-5", (string)status["model"]!);

        Assert.Equal(HttpStatusCode.NoContent, (await _http.DeleteAsync("/api/intake/ai")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _http.DeleteAsync("/api/intake/ai")).StatusCode);

        var off = await Json(await _http.GetAsync("/api/intake/ai"), HttpStatusCode.OK);
        Assert.False((bool)off["configured"]!);
        Assert.Null(off["model"]);
    }
}
