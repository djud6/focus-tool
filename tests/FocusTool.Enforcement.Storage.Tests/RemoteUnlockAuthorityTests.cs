using System.Net;
using System.Text;
using System.Text.Json;
using FocusTool.Core.Rules;
using FocusTool.Core.Storage;
using FocusTool.Enforcement.Storage;

namespace FocusTool.Enforcement.Storage.Tests;

/// <summary>
/// Stands in for the Cloudflare Worker, following its contract, with switches for
/// the failures that must all answer "not served".
/// </summary>
internal sealed class FakeStore : HttpMessageHandler
{
    public const long SevenDays = 7 * 24 * 60 * 60;

    public string? Fingerprint { get; set; }
    public long ElapsedSeconds { get; set; }
    public long RequiredSeconds { get; set; } = SevenDays;
    public bool? CompleteOverride { get; set; }

    public bool Unreachable { get; set; }
    public HttpStatusCode? ForceStatus { get; set; }
    public string? ForceBody { get; set; }

    public List<(string Method, string Path, string? Body, string? Authorization)> Calls { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        Calls.Add((request.Method.Method, request.RequestUri!.PathAndQuery, body, request.Headers.Authorization?.ToString()));

        if (Unreachable) throw new HttpRequestException("simulated network failure");
        if (ForceStatus is { } status) return Respond(status, ForceBody ?? "{}");
        if (ForceBody is not null) return Respond(HttpStatusCode.OK, ForceBody);

        switch (request.Method.Method)
        {
            case "GET":
                return Fingerprint is null ? Respond(HttpStatusCode.NotFound, "{}") : Respond(HttpStatusCode.OK, State());

            case "PUT":
                var requested = JsonDocument.Parse(body!).RootElement.GetProperty("fingerprint").GetString();
                if (requested != Fingerprint)
                {
                    Fingerprint = requested;
                    ElapsedSeconds = 0;
                    return Respond(HttpStatusCode.Created, State());
                }
                return Respond(HttpStatusCode.OK, State());

            case "DELETE":
                if (Fingerprint is null) return Respond(HttpStatusCode.NotFound, "{}");
                if (request.RequestUri!.Query.Contains("consumed") && ElapsedSeconds < RequiredSeconds)
                {
                    return Respond(HttpStatusCode.Conflict, "{}");
                }
                Fingerprint = null;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        return Respond(HttpStatusCode.MethodNotAllowed, "{}");
    }

    private string State() => JsonSerializer.Serialize(new
    {
        requestId = "r-1",
        fingerprint = Fingerprint,
        requestedAtUtc = "2026-09-15T09:00:00Z",
        elapsedSeconds = ElapsedSeconds,
        requiredSeconds = RequiredSeconds,
        complete = CompleteOverride ?? ElapsedSeconds >= RequiredSeconds,
        serverNowUtc = "2026-09-16T09:00:00Z"
    });

    private static HttpResponseMessage Respond(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

internal sealed class RecordingRequestStore : IUnlockRequestStore
{
    public List<PendingUnlockRequest> Saved { get; } = [];

    public Task<IReadOnlyList<PendingUnlockRequest>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PendingUnlockRequest>>(Saved.TakeLast(1).ToArray());

    public Task<PendingUnlockRequest?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Saved.LastOrDefault(r => r.Id == id));

    public Task SaveAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default)
    {
        Saved.Add(request);
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(true);
}

public class RemoteUnlockAuthorityTests
{
    private const string Secret = "the-shared-secret";
    private const string Device = "laptop-0001";
    private static readonly string FingerprintA = new('a', 64);
    private static readonly string FingerprintB = new('b', 64);

    private static PendingUnlockRequest Request(string fingerprint, long cachedElapsed = 0) => new(
        Guid.NewGuid(),
        new RuleSet([new Rule("r1", RuleKind.Website, "youtube.com", RuleTier.Blocked)]),
        "base-version",
        fingerprint,
        RequestedAtTrustedUtc: null,
        cachedElapsed,
        LastCreditedTrustedUtc: null);

    private static (RemoteUnlockAuthority Authority, FakeStore Server, RecordingRequestStore Local) Build()
    {
        var server = new FakeStore();
        var local = new RecordingRequestStore();
        var authority = new RemoteUnlockAuthority(new Uri("https://store.example"), Secret, Device, local, server);
        return (authority, server, local);
    }

    [Fact]
    public void RefusesToSendTheSecretOverPlainHttpToAnotherMachine()
    {
        Assert.Throws<ArgumentException>(() =>
            new RemoteUnlockAuthority(new Uri("http://store.example"), Secret, Device, new RecordingRequestStore()));
    }

    [Fact]
    public void AllowsPlainHttpOnlyToThisMachine()
    {
        using var authority = new RemoteUnlockAuthority(
            new Uri("http://127.0.0.1:8787"), Secret, Device, new RecordingRequestStore(), new FakeStore());
    }

    [Fact]
    public async Task SendsTheBearerSecret()
    {
        var (authority, server, _) = Build();
        server.Fingerprint = FingerprintA;

        await authority.IsServedAsync(Request(FingerprintA));

        Assert.Equal($"Bearer {Secret}", server.Calls.Single().Authorization);
    }

    [Fact]
    public async Task IsServedWhenTheServerConfirmsThisProposalHasWaitedSevenDays()
    {
        var (authority, server, _) = Build();
        server.Fingerprint = FingerprintA;
        server.ElapsedSeconds = FakeStore.SevenDays;

        Assert.True(await authority.IsServedAsync(Request(FingerprintA)));
    }

    [Fact]
    public async Task IsNotServedOneSecondEarly()
    {
        var (authority, server, _) = Build();
        server.Fingerprint = FingerprintA;
        server.ElapsedSeconds = FakeStore.SevenDays - 1;

        Assert.False(await authority.IsServedAsync(Request(FingerprintA)));
    }

    /// <summary>
    /// The reason "is it served" is its own question. The request carries a cached
    /// elapsed figure for display. If the server cannot be reached, that cache must
    /// not be believed, or the remote store's entire purpose is undone.
    /// </summary>
    [Fact]
    public async Task AStaleCachedFigureSayingSevenDaysIsIgnoredWhenTheServerIsUnreachable()
    {
        var (authority, server, _) = Build();
        server.Unreachable = true;

        Assert.False(await authority.IsServedAsync(Request(FingerprintA, cachedElapsed: FakeStore.SevenDays * 2)));
    }

    [Fact]
    public async Task AWrongSecretIsNotServed()
    {
        var (authority, server, _) = Build();
        server.ForceStatus = HttpStatusCode.Unauthorized;

        Assert.False(await authority.IsServedAsync(Request(FingerprintA)));
    }

    [Fact]
    public async Task AMalformedReplyIsNotServed()
    {
        var (authority, server, _) = Build();
        server.ForceBody = "this is not json";

        Assert.False(await authority.IsServedAsync(Request(FingerprintA)));
    }

    [Fact]
    public async Task ServedWaitsForADifferentProposalDoNotCount()
    {
        var (authority, server, _) = Build();
        server.Fingerprint = FingerprintB;
        server.ElapsedSeconds = FakeStore.SevenDays;

        Assert.False(await authority.IsServedAsync(Request(FingerprintA)));
    }

    /// <summary>
    /// A misconfigured or hostile server claiming a much shorter requirement changes
    /// nothing, because this side recomputes against its own seven days.
    /// </summary>
    [Fact]
    public async Task AServerClaimingAShorterWaitCannotShortenIt()
    {
        var (authority, server, _) = Build();
        server.Fingerprint = FingerprintA;
        server.ElapsedSeconds = 60;
        server.RequiredSeconds = 1;
        server.CompleteOverride = true;

        Assert.False(await authority.IsServedAsync(Request(FingerprintA)));
    }

    [Fact]
    public async Task RefreshingOpensTheRequestOnTheServerIfItHasNone()
    {
        var (authority, server, local) = Build();

        var refreshed = await authority.RefreshAsync(Request(FingerprintA));

        Assert.Equal(FingerprintA, server.Fingerprint);
        Assert.Contains(server.Calls, c => c.Method == "PUT");
        Assert.NotNull(refreshed.LastCreditedTrustedUtc);
        Assert.Single(local.Saved);
    }

    [Fact]
    public async Task RefreshingTakesTheElapsedTimeFromTheServer()
    {
        var (authority, server, _) = Build();
        server.Fingerprint = FingerprintA;
        server.ElapsedSeconds = 3 * 24 * 60 * 60;

        var refreshed = await authority.RefreshAsync(Request(FingerprintA, cachedElapsed: 999));

        Assert.Equal(3 * 24 * 60 * 60, refreshed.ElapsedSeconds);
    }

    [Fact]
    public async Task RefreshingReplacesAnOlderProposalOnTheServer()
    {
        var (authority, server, _) = Build();
        server.Fingerprint = FingerprintB;
        server.ElapsedSeconds = 5 * 24 * 60 * 60;

        var refreshed = await authority.RefreshAsync(Request(FingerprintA));

        Assert.Equal(FingerprintA, server.Fingerprint);
        Assert.Equal(0, refreshed.ElapsedSeconds);
    }

    [Fact]
    public async Task WhenUnreachableRefreshingShowsPausedAndSavesNothing()
    {
        var (authority, server, local) = Build();
        server.Unreachable = true;

        var refreshed = await authority.RefreshAsync(Request(FingerprintA, cachedElapsed: 1234));

        Assert.Null(refreshed.LastCreditedTrustedUtc);
        Assert.Equal(1234, refreshed.ElapsedSeconds);
        Assert.Empty(local.Saved);
    }

    [Fact]
    public async Task OnlyTheFingerprintIsEverSentNeverTheRules()
    {
        var (authority, server, _) = Build();

        await authority.OpenedAsync(Request(FingerprintA));

        var sent = server.Calls.Single(c => c.Method == "PUT").Body!;

        Assert.DoesNotContain("youtube", sent, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(FingerprintA, JsonDocument.Parse(sent).RootElement.GetProperty("fingerprint").GetString());
        Assert.Single(JsonDocument.Parse(sent).RootElement.EnumerateObject());
    }

    [Fact]
    public async Task AbandoningAndConsumingTellTheServerWhy()
    {
        var (authority, server, _) = Build();
        server.Fingerprint = FingerprintA;
        await authority.AbandonedAsync(Request(FingerprintA));

        server.Fingerprint = FingerprintA;
        server.ElapsedSeconds = FakeStore.SevenDays;
        await authority.ConsumedAsync(Request(FingerprintA));

        Assert.Contains(server.Calls, c => c.Method == "DELETE" && c.Path.Contains("reason=abandoned"));
        Assert.Contains(server.Calls, c => c.Method == "DELETE" && c.Path.Contains("reason=consumed"));
    }

    [Fact]
    public async Task ClosingNeverThrowsWhenTheServerIsDown()
    {
        var (authority, server, _) = Build();
        server.Unreachable = true;

        await authority.AbandonedAsync(Request(FingerprintA));
        await authority.ConsumedAsync(Request(FingerprintA));
        await authority.OpenedAsync(Request(FingerprintA));
    }

    [Fact]
    public async Task TheCallersOwnCancellationIsNotSwallowed()
    {
        var (authority, server, _) = Build();
        server.Fingerprint = FingerprintA;

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            authority.IsServedAsync(Request(FingerprintA), cancelled.Token));
    }
}
