using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace FocusTool.Time;

/// <summary>
/// Reads the time directly from a network time server.
/// </summary>
/// <remarks>
/// Implemented against the protocol rather than through the Windows Time service,
/// deliberately. That service is stopped with one command by any administrator,
/// and on this machine it is already stopped. Reading the time the operating
/// system has synchronised to would mean reading a number the user controls.
///
/// These responses are <b>not authenticated</b>. Nothing in the protocol proves
/// the answer came from the server whose name was dialled, so a single line in
/// the hosts file redirects it to a local listener that can answer anything. That
/// is why <see cref="IsAuthenticated"/> is false here and why agreement requires
/// at least one source where it is true.
/// </remarks>
public sealed class NtpTimeSource : ITimeSource
{
    private static readonly DateTimeOffset NtpEpoch = new(1900, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly string _host;
    private readonly int _port;

    public NtpTimeSource(string host, int port = 123)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        _host = host;
        _port = port;
        Name = host;
    }

    public string Name { get; }

    public bool IsAuthenticated => false;

    public async Task<DateTimeOffset?> GetUtcAsync(CancellationToken cancellationToken = default)
    {
        var request = new byte[48];

        // Leap indicator 0, version 3, mode 3 (client).
        request[0] = 0x1B;

        // Resolved explicitly rather than through UdpClient.Connect, which does a
        // *blocking* DNS lookup. All sources are queried in parallel, so several
        // blocking lookups at once starve the thread pool and the whole batch
        // misses its deadline. Observed in the running service: the first several
        // synchronisations failed with no source responding, while the diagnostic,
        // which queries one at a time, always succeeded.
        var addresses = await Dns.GetHostAddressesAsync(_host, cancellationToken).ConfigureAwait(false);
        if (addresses.Length == 0) return null;

        var endpoint = new IPEndPoint(addresses[0], _port);

        using var udp = new UdpClient(addresses[0].AddressFamily);

        await udp.SendAsync(request, endpoint, cancellationToken).ConfigureAwait(false);
        var response = await udp.ReceiveAsync(cancellationToken).ConfigureAwait(false);

        var buffer = response.Buffer;
        if (buffer.Length < 48) return null;

        // Transmit timestamp: seconds since the epoch, then a binary fraction.
        var seconds = BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(40, 4));
        var fraction = BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(44, 4));

        if (seconds == 0 && fraction == 0) return null;

        var milliseconds = (seconds * 1000L) + ((fraction * 1000L) / 0x1_0000_0000L);

        return NtpEpoch.AddMilliseconds(milliseconds);
    }
}

/// <summary>
/// Reads the time from the date header of an encrypted web response.
/// </summary>
/// <remarks>
/// <b>What this defeats and what it does not, precisely.</b>
///
/// With ordinary certificate validation, redirecting the hostname to a local
/// listener fails, because that listener cannot present a valid certificate for
/// the name. That is a genuine improvement over plain network time and is why
/// <see cref="IsAuthenticated"/> is true here.
///
/// It does not defeat an administrator who installs their own root certificate
/// authority, because their forged certificate would then validate. Supplying
/// <c>pinnedPublicKeyHashes</c> closes that too, since a pin ignores the trust
/// store entirely.
///
/// Neither defeats someone editing the pins out of the binary, and the author of
/// this tool can do that. That is the honest ceiling of local time and the reason
/// the hosted store exists. Resolution is one second, which is well inside the
/// agreement tolerance.
/// </remarks>
public sealed class HttpsDateTimeSource : ITimeSource, IDisposable
{
    private readonly HttpClient _client;
    private readonly Uri _endpoint;

    /// <param name="pinnedPublicKeyHashes">
    /// Base64 SHA-256 hashes of the server's subject public key info. Optional.
    /// When empty, ordinary certificate validation is used. Capture current values
    /// with <see cref="CapturePublicKeyHashAsync"/> rather than guessing, because a
    /// wrong pin makes the source permanently unreachable.
    /// </param>
    public HttpsDateTimeSource(Uri endpoint, IEnumerable<string>? pinnedPublicKeyHashes = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        _endpoint = endpoint;
        Name = endpoint.Host;

        var pins = pinnedPublicKeyHashes?.ToHashSet(StringComparer.Ordinal) ?? [];
        IsPinned = pins.Count > 0;

        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.None,
            // The date header is generated per response, so a cached one would be
            // stale by exactly the amount that matters.
            PooledConnectionLifetime = TimeSpan.FromMinutes(2)
        };

        if (IsPinned)
        {
            handler.SslOptions.RemoteCertificateValidationCallback =
                (_, certificate, _, _) => certificate is not null && pins.Contains(PublicKeyHash(certificate));
        }

        _client = new HttpClient(handler);

        // Some endpoints, GitHub's API among them, refuse requests without one and
        // simply return nothing. Found by running against the real internet rather
        // than by reading documentation.
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("FocusTool/0.1 (+local time check)");
    }

    public string Name { get; }

    /// <summary>
    /// True because the response is bound by encryption to the name that was
    /// dialled. See the remarks on this class for exactly what that is worth.
    /// </summary>
    public bool IsAuthenticated => true;

    /// <summary>True when validation ignores the trust store and checks a pinned key.</summary>
    public bool IsPinned { get; }

    public async Task<DateTimeOffset?> GetUtcAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, _endpoint);

        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };

        using var response = await _client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        return response.Headers.Date;
    }

    /// <summary>
    /// Fetches an endpoint's current public key hash, for putting into configuration.
    /// </summary>
    /// <remarks>
    /// Run this at a moment you believe the machine is not being interfered with,
    /// and treat the result as configuration rather than something to recompute
    /// automatically. A pin captured through an attacker's certificate pins the
    /// attacker.
    /// </remarks>
    public static async Task<string?> CapturePublicKeyHashAsync(
        Uri endpoint,
        CancellationToken cancellationToken = default)
    {
        string? captured = null;

        var handler = new SocketsHttpHandler();
        handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, errors) =>
        {
            if (certificate is null || errors != System.Net.Security.SslPolicyErrors.None) return false;
            captured = PublicKeyHash(certificate);
            return true;
        };

        using var client = new HttpClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Head, endpoint);

        try
        {
            using var _ = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return null;
        }

        return captured;
    }

    private static string PublicKeyHash(X509Certificate certificate)
    {
        // Hash the subject public key info rather than the whole certificate, so
        // the pin survives ordinary certificate renewal on the same key pair.
        if (certificate is X509Certificate2 supplied)
        {
            // Owned by the validation callback. Read it, do not dispose it.
            return HashOf(supplied);
        }

        using var parsed = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        return HashOf(parsed);
    }

    private static string HashOf(X509Certificate2 certificate) =>
        Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));

    public void Dispose() => _client.Dispose();
}

/// <summary>The default source set.</summary>
/// <remarks>
/// Independence here means independent operators and independent protocols, not
/// just different hostnames. A round-robin pool is deliberately not used: the
/// operator behind any given response from a pool is arbitrary, which is the
/// opposite of what "several independent sources agree" is supposed to mean.
/// </remarks>
public static class TimeSourceDefaults
{
    public static IReadOnlyList<string> NtpHosts { get; } =
    [
        "time.cloudflare.com",
        "time.google.com",
        "time.windows.com",
        "time.apple.com"
    ];

    public static IReadOnlyList<Uri> HttpsEndpoints { get; } =
    [
        new("https://www.cloudflare.com"),
        new("https://www.microsoft.com"),
        new("https://api.github.com"),
        new("https://www.apple.com")
    ];

    /// <param name="pinsByHost">
    /// Optional pinned key hashes per host. Strongly recommended, and capturable
    /// with <see cref="HttpsDateTimeSource.CapturePublicKeyHashAsync"/>.
    /// </param>
    public static IReadOnlyList<ITimeSource> Create(
        IReadOnlyDictionary<string, IReadOnlyList<string>>? pinsByHost = null)
    {
        var sources = new List<ITimeSource>();

        foreach (var host in NtpHosts)
        {
            sources.Add(new NtpTimeSource(host));
        }

        foreach (var endpoint in HttpsEndpoints)
        {
            IReadOnlyList<string>? pins = null;
            pinsByHost?.TryGetValue(endpoint.Host, out pins);
            sources.Add(new HttpsDateTimeSource(endpoint, pins));
        }

        return sources;
    }
}
