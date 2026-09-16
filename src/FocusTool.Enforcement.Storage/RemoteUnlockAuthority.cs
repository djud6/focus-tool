using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FocusTool.Core.Storage;

namespace FocusTool.Enforcement.Storage;

/// <summary>
/// Asks the remote state store whether a wait has been served.
/// </summary>
/// <remarks>
/// The server measures the wait on its own clock from a creation time nothing on
/// this machine can change. This class never tells the server how long anything
/// has taken; it only opens, asks, and closes.
///
/// <b>Every failure answers "not served".</b> An unreachable server, a timeout, a
/// wrong secret, a malformed reply, a fingerprint mismatch: all of them leave the
/// change unapplied and the countdown shown as paused. Restrictions stay on
/// throughout. Failing toward locked is the direction the brief chose.
///
/// Only a fingerprint is sent, never the rules.
/// </remarks>
public sealed class RemoteUnlockAuthority : IUnlockAuthority, IDisposable
{
    /// <summary>Seven days, restated here so a server cannot shorten it.</summary>
    private const long RequiredSeconds = 7 * 24 * 60 * 60;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly IUnlockRequestStore _store;
    private readonly string _requestPath;

    /// <param name="handler">Supplied by tests. Production uses a handler that never follows redirects.</param>
    public RemoteUnlockAuthority(
        Uri baseUrl,
        string secret,
        string deviceId,
        IUnlockRequestStore store,
        HttpMessageHandler? handler = null)
    {
        ArgumentNullException.ThrowIfNull(baseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);

        // The bearer secret must never travel in cleartext. Plain HTTP is allowed
        // only to this machine, which is how the store is tested under Wrangler.
        var loopback = baseUrl.IsLoopback;
        if (baseUrl.Scheme != Uri.UriSchemeHttps && !(baseUrl.Scheme == Uri.UriSchemeHttp && loopback))
        {
            throw new ArgumentException("The remote store must be reached over HTTPS.", nameof(baseUrl));
        }

        _store = store ?? throw new ArgumentNullException(nameof(store));
        _requestPath = $"v1/devices/{Uri.EscapeDataString(deviceId)}/request";

        // No redirects. The store never legitimately redirects, and following one
        // could carry the request somewhere it was not meant to go.
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(baseUrl.AbsoluteUri.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(10)
        };

        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
    }

    public async Task OpenedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default)
    {
        // Best effort. If the server is unreachable now, the next refresh opens the
        // request instead, and the server's wait starts from that later moment.
        // That can only lengthen the wait, never shorten it.
        await TryOpenAsync(request.ProposalFingerprint, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PendingUnlockRequest> RefreshAsync(
        PendingUnlockRequest request,
        CancellationToken cancellationToken = default)
    {
        var (reachable, remote) = await TryGetAsync(cancellationToken).ConfigureAwait(false);

        if (reachable && (remote is null || remote.Fingerprint != request.ProposalFingerprint))
        {
            // The server has nothing for this proposal, or has an older one. Open it
            // now. Replacing a different request restarts its wait, which is correct:
            // the laptop is asking for something else.
            remote = await TryOpenAsync(request.ProposalFingerprint, cancellationToken).ConfigureAwait(false);
            reachable = remote is not null;
        }

        if (!reachable || remote is null)
        {
            // Shown as paused. The stored elapsed figure is left as it was, but it is
            // display only and is never used to decide anything.
            return request with { LastCreditedTrustedUtc = null };
        }

        var updated = request with
        {
            ElapsedSeconds = remote.ElapsedSeconds,
            RequestedAtTrustedUtc = remote.RequestedAtUtc,
            LastCreditedTrustedUtc = remote.ServerNowUtc
        };

        await _store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);

        return updated;
    }

    public async Task<bool> IsServedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default)
    {
        // Always a fresh question to the server. Never answered from the cached
        // elapsed figure on the request, which could be stale.
        var (reachable, remote) = await TryGetAsync(cancellationToken).ConfigureAwait(false);

        return reachable
            && remote is not null
            && remote.Fingerprint == request.ProposalFingerprint
            && remote.Complete
            // Recomputed against this side's own seven days, so a misconfigured or
            // hostile server reporting a shorter requirement changes nothing.
            && remote.ElapsedSeconds >= RequiredSeconds;
    }

    public Task ConsumedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default) =>
        TryDeleteAsync("consumed", cancellationToken);

    public Task AbandonedAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default) =>
        TryDeleteAsync("abandoned", cancellationToken);

    private async Task<(bool Reachable, RemoteRequest? Request)> TryGetAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _http.GetAsync(_requestPath, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound) return (true, null);
            if (!response.IsSuccessStatusCode) return (false, null);

            var body = await response.Content
                .ReadFromJsonAsync<RemoteRequest>(Json, cancellationToken)
                .ConfigureAwait(false);

            return body is null || !body.IsWellFormed ? (false, null) : (true, body);
        }
        catch (Exception ex) when (IsTransient(ex, cancellationToken))
        {
            return (false, null);
        }
    }

    private async Task<RemoteRequest?> TryOpenAsync(string fingerprint, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _http
                .PutAsJsonAsync(_requestPath, new { fingerprint }, Json, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode) return null;

            var body = await response.Content
                .ReadFromJsonAsync<RemoteRequest>(Json, cancellationToken)
                .ConfigureAwait(false);

            return body is { IsWellFormed: true } && body.Fingerprint == fingerprint ? body : null;
        }
        catch (Exception ex) when (IsTransient(ex, cancellationToken))
        {
            return null;
        }
    }

    private async Task TryDeleteAsync(string reason, CancellationToken cancellationToken)
    {
        try
        {
            using var _ = await _http
                .DeleteAsync($"{_requestPath}?reason={reason}", cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (IsTransient(ex, cancellationToken))
        {
            // Best effort. A request left behind on the server is harmless: the next
            // different proposal replaces it, and it authorises nothing on its own.
        }
    }

    /// <summary>
    /// Network, timeout and parsing failures are expected and mean "not served".
    /// Cancellation requested by the caller is not swallowed.
    /// </summary>
    private static bool IsTransient(Exception ex, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested
        && ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException;

    public void Dispose() => _http.Dispose();

    private sealed record RemoteRequest(
        string? RequestId,
        string? Fingerprint,
        DateTimeOffset? RequestedAtUtc,
        long ElapsedSeconds,
        long RequiredSeconds,
        bool Complete,
        DateTimeOffset? ServerNowUtc)
    {
        public bool IsWellFormed =>
            !string.IsNullOrEmpty(Fingerprint)
            && RequestedAtUtc is not null
            && ServerNowUtc is not null
            && ElapsedSeconds >= 0;
    }
}
