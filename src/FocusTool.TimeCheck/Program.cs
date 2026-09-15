using FocusTool.Time;

// A diagnostic for the trusted clock.
//
// Two jobs. It tells you whether this machine can actually reach agreement on the
// time, which is worth knowing before anything depends on a countdown. And it
// captures the certificate pins that harden the clock against an administrator
// who installs their own root certificate authority.
//
//   dotnet run --project src/FocusTool.TimeCheck
//   dotnet run --project src/FocusTool.TimeCheck -- --capture-pins

var capturePins = args.Contains("--capture-pins", StringComparer.OrdinalIgnoreCase);

var sources = TimeSourceDefaults.Create();

Console.WriteLine("Sources");
Console.WriteLine(new string('-', 72));

foreach (var source in sources)
{
    using var perSource = new CancellationTokenSource(TimeSpan.FromSeconds(5));

    try
    {
        var utc = await source.GetUtcAsync(perSource.Token);
        var answer = utc?.ToString("O") ?? "no response";
        Console.WriteLine($"  {source.Name,-24} authenticated={source.IsAuthenticated,-5}  {answer}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  {source.Name,-24} authenticated={source.IsAuthenticated,-5}  failed: {ex.GetType().Name}");
    }
}

Console.WriteLine();
Console.WriteLine("Agreement");
Console.WriteLine(new string('-', 72));

var clock = new TrustedClock(sources, new InterruptTimeClock(), new NullAnchorStore());
var status = await clock.SynchroniseAsync();

Console.WriteLine($"  state             {status.State}");
Console.WriteLine($"  agreeing sources  {status.AgreeingSources}");
Console.WriteLine($"  spread            {status.Spread}");
Console.WriteLine($"  failure           {status.LastFailure}");
Console.WriteLine($"  trusted now       {status.NowUtc?.ToString("O") ?? "none"}");

if (status.State != TrustedTimeState.Trusted)
{
    Console.WriteLine();
    Console.WriteLine("  Time is NOT trusted on this machine. Countdowns would pause rather than");
    Console.WriteLine("  advance. Check connectivity and whether outbound UDP port 123 is blocked.");
}

if (!capturePins)
{
    Console.WriteLine();
    Console.WriteLine("Run with --capture-pins to collect certificate pins for configuration.");
    return;
}

Console.WriteLine();
Console.WriteLine("Certificate pins");
Console.WriteLine(new string('-', 72));
Console.WriteLine("  Capture these only when you believe the machine is not being interfered");
Console.WriteLine("  with. A pin captured through an attacker's certificate pins the attacker.");
Console.WriteLine();

foreach (var endpoint in TimeSourceDefaults.HttpsEndpoints)
{
    using var perEndpoint = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var pin = await HttpsDateTimeSource.CapturePublicKeyHashAsync(endpoint, perEndpoint.Token);
    Console.WriteLine($"  {endpoint.Host,-24} {pin ?? "capture failed"}");
}

Console.WriteLine();
Console.WriteLine("  Pins change when a server rotates its key pair. Store more than one per");
Console.WriteLine("  host where you can, and expect to refresh them.");

/// <summary>
/// The diagnostic deliberately keeps no state, so a run can never move the real
/// high-water mark and lock the machine out of its own countdowns.
/// </summary>
internal sealed class NullAnchorStore : ITimeAnchorStore
{
    public Task<DateTimeOffset?> LoadHighWaterUtcAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<DateTimeOffset?>(null);

    public Task SaveHighWaterUtcAsync(DateTimeOffset highWaterUtc, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
