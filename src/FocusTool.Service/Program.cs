using System.Security.Cryptography;
using System.Text;
using FocusTool.Api.Enforcement;
using FocusTool.Api.Insight;
using FocusTool.Api.Personal;
using FocusTool.Core.Storage;
using FocusTool.Enforcement.Storage;
using FocusTool.Time;

var builder = WebApplication.CreateBuilder(args);

// The remote store's address and shared secret, written during deployment (see
// remote/README.md). Read from ProgramData rather than the repository because it
// holds the secret. Environment variables are re-applied afterwards so they still
// win, which is how tests and one-off runs point the service somewhere else.
builder.Configuration.AddJsonFile(
    Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FocusTool",
        "remote.json"),
    optional: true,
    reloadOnChange: false);
builder.Configuration.AddEnvironmentVariables();

// Loopback only, on a fixed port so the UI and the contract agree without
// discovery. Binding anything else would put the rules on the network.
builder.WebHost.UseUrls("http://127.0.0.1:47810");

var database = new EnforcementDatabase(
    builder.Configuration["FocusTool:DatabasePath"] ?? EnforcementDatabase.DefaultPath);

builder.Services.AddSingleton(database);

builder.Services.AddSingleton<ITimeAnchorStore>(_ => new SqliteTimeAnchorStore(database));

builder.Services.AddSingleton<IMonotonicClock, InterruptTimeClock>();

builder.Services.AddSingleton<ITrustedClock>(services => new TrustedClock(
    TimeSourceDefaults.Create(),
    services.GetRequiredService<IMonotonicClock>(),
    services.GetRequiredService<ITimeAnchorStore>()));

builder.Services.AddSingleton<IRuleStore>(services =>
    new SqliteRuleStore(database, services.GetRequiredService<ITrustedClock>()));

builder.Services.AddSingleton<IUnlockRequestStore>(_ => new SqliteUnlockRequestStore(database));

builder.Services.AddSingleton(services => new ScheduleClock(services.GetRequiredService<ITrustedClock>()));
builder.Services.AddSingleton<IScheduleClock>(services => services.GetRequiredService<ScheduleClock>());

builder.Services.AddSingleton<ILockStore>(_ => new SqliteLockStore(database));

// The uninstall wait: five days on the machine's own timer, so it counts offline.
builder.Services.AddSingleton<IUninstallStore>(_ => new SqliteUninstallStore(database));
builder.Services.AddSingleton<UninstallService>();
builder.Services.AddHostedService<UninstallTicker>();

// Breaks: a fixed time with the non-permanent rules lifted, ending on its own.
builder.Services.AddSingleton<IBreakStore>(_ => new SqliteBreakStore(database));
builder.Services.AddSingleton<BreakService>();
builder.Services.AddSingleton<FocusTool.Enforcement.IBreakGate>(services => services.GetRequiredService<BreakService>());
builder.Services.AddHostedService<BreakTicker>();

// Who decides when a seven-day wait is served. The remote store when configured,
// because a countdown on this machine can be edited by the person it restrains.
// Local otherwise, so the tool works before the Worker is deployed.
var remoteUrl = builder.Configuration["FocusTool:Remote:BaseUrl"];
var remoteSecret = builder.Configuration["FocusTool:Remote:Secret"];
var remoteConfigured = !string.IsNullOrWhiteSpace(remoteUrl) && !string.IsNullOrWhiteSpace(remoteSecret);

if (string.IsNullOrWhiteSpace(remoteUrl) != string.IsNullOrWhiteSpace(remoteSecret))
{
    // Half-configured is a mistake made at install time, not an outage. Quietly
    // falling back to the local countdown would silently downgrade the one
    // protection this configuration exists to turn on, so refuse to start instead.
    throw new InvalidOperationException(
        "The remote store is half-configured. Set both FocusTool:Remote:BaseUrl and "
        + "FocusTool:Remote:Secret, or neither.");
}

if (remoteConfigured)
{
    builder.Services.AddSingleton<IUnlockAuthority>(services => new RemoteUnlockAuthority(
        new Uri(remoteUrl!),
        remoteSecret!,
        // Overridable so verification runs against the live store use a throwaway
        // device and never write test events into the real device's history.
        builder.Configuration["FocusTool:Remote:DeviceId"] is { Length: >= 8 } overrideId
            ? overrideId
            : DeviceIdentity.LoadOrCreate(),
        services.GetRequiredService<IUnlockRequestStore>()));
}
else
{
    builder.Services.AddSingleton<IUnlockAuthority>(services => new LocalUnlockAuthority(
        services.GetRequiredService<IUnlockRequestStore>(),
        services.GetRequiredService<ITrustedClock>()));
}
builder.Services.AddSingleton<CommitmentLockService>();
builder.Services.AddSingleton<RuleProposalService>();

builder.Services.AddHostedService<TrustedTimeTicker>();

// --- Enforcement. Off unless FocusTool:Enforcement:Enabled is true, so running the
// service on a development machine never writes browser policy or kills a process. ---

var enforcementOptions = new FocusTool.Enforcement.Windows.EnforcementOptions
{
    Mode = builder.Configuration.GetValue("FocusTool:Enforcement:Mode", FocusTool.Enforcement.Windows.EnforcementMode.Off),
    TerminateProcesses = builder.Configuration.GetValue("FocusTool:Enforcement:TerminateProcesses", false),
    RevertPolicyOnShutdown = builder.Configuration.GetValue("FocusTool:Enforcement:RevertPolicyOnShutdown", false),
    AutoRevertAfter = builder.Configuration.GetValue<TimeSpan?>("FocusTool:Enforcement:AutoRevertAfter", null),
    LockBrowserWithoutExtension =
        builder.Configuration.GetValue("FocusTool:Enforcement:LockBrowserWithoutExtension", false)
};

builder.Services.AddSingleton(enforcementOptions);
builder.Services.AddSingleton(new FocusTool.Enforcement.EnforcementSwitch(
    enforcementOptions.Mode == FocusTool.Enforcement.Windows.EnforcementMode.Enforce));
builder.Services.AddSingleton<FocusTool.Enforcement.IPolicyRegistry, FocusTool.Enforcement.Windows.WindowsPolicyRegistry>();
builder.Services.AddSingleton<FocusTool.Enforcement.IProcessController, FocusTool.Enforcement.Windows.WindowsProcessController>();
builder.Services.AddSingleton<FocusTool.Enforcement.IBrowserClassifier, FocusTool.Enforcement.Windows.WindowsBrowserClassifier>();
// Whether the extension, loaded from its folder, is really there. Shared by the
// check-in endpoints and the reconciler.
builder.Services.AddSingleton(services =>
    new FocusTool.Enforcement.Browser.ExtensionLiveness(services.GetRequiredService<IMonotonicClock>()));
builder.Services.AddSingleton<FocusTool.Enforcement.Browser.IExtensionInstallProbe,
    FocusTool.Enforcement.Windows.EdgeProfileExtensionProbe>();

builder.Services.AddSingleton(services => new FocusTool.Enforcement.EnforcementReconciler(
    services.GetRequiredService<FocusTool.Enforcement.IPolicyRegistry>(),
    services.GetRequiredService<FocusTool.Enforcement.IProcessController>(),
    services.GetRequiredService<FocusTool.Enforcement.IBrowserClassifier>(),
    services.GetRequiredService<FocusTool.Contracts.Insight.IInsightSink>(),
    services.GetRequiredService<FocusTool.Enforcement.Browser.ExtensionLiveness>(),
    services.GetRequiredService<FocusTool.Enforcement.Browser.IExtensionInstallProbe>()));
builder.Services.AddHostedService<FocusTool.Enforcement.Windows.EnforcementLoop>();

// --- Personal side. Separate databases, and no shared types with the above. ---

var personalDatabase = new FocusTool.Personal.Storage.PersonalDatabase(
    builder.Configuration["FocusTool:PersonalDatabasePath"]
    ?? FocusTool.Personal.Storage.PersonalDatabase.DefaultPath);

var insightDatabase = new FocusTool.Insight.InsightDatabase(
    builder.Configuration["FocusTool:InsightDatabasePath"]
    ?? FocusTool.Insight.InsightDatabase.DefaultPath);

builder.Services.AddSingleton(personalDatabase);
builder.Services.AddSingleton(insightDatabase);

builder.Services.AddSingleton<FocusTool.Personal.ITaskStore>(
    _ => new FocusTool.Personal.Storage.SqliteTaskStore(personalDatabase));
builder.Services.AddSingleton<FocusTool.Personal.IPomodoroStore>(
    _ => new FocusTool.Personal.Storage.SqlitePomodoroStore(personalDatabase));
builder.Services.AddSingleton<FocusTool.Personal.ICalendarStore>(
    _ => new FocusTool.Personal.Storage.SqliteCalendarStore(personalDatabase));

builder.Services.AddSingleton<FocusTool.Contracts.Insight.IInsightSink>(
    _ => new FocusTool.Insight.SqliteInsightSink(insightDatabase));
builder.Services.AddSingleton<FocusTool.Contracts.Insight.IInsightReader>(
    _ => new FocusTool.Insight.SqliteInsightReader(insightDatabase));

builder.Services.AddSingleton<FocusTool.Insight.Scoreboard>();


// The adapter lives here because this is the only assembly allowed to see both
// sides. The personal modules get the same trusted clock without ever naming it.
builder.Services.AddSingleton<FocusTool.Personal.IPersonalClock>(
    services => new TrustedClockAdapter(services.GetRequiredService<ITrustedClock>()));

var app = builder.Build();

await database.InitialiseAsync();
await personalDatabase.InitialiseAsync();
await insightDatabase.InitialiseAsync();

// The permanent tier cannot arrive through the API, because the classifier refuses
// any proposal that creates one. It has to be installed here instead. Seeding only
// ever adds, so running it again after an update cannot weaken anything.
var seeded = await FocusTool.Enforcement.PermanentRuleSeeder.SeedAsync(
    app.Services.GetRequiredService<IRuleStore>());

if (seeded > 0)
{
    app.Logger.LogInformation("Seeded {Count} permanent rule(s).", seeded);
}

if (remoteConfigured)
{
    app.Logger.LogInformation("Seven-day waits are measured by the remote store at {Url}.", remoteUrl);
}
else
{
    app.Logger.LogWarning(
        "No remote store is configured, so seven-day waits are measured on this machine, where the "
        + "countdown can be edited. Deploy the Worker in remote/ and set FocusTool:Remote:BaseUrl and "
        + "FocusTool:Remote:Secret to close that.");
}

var token = ApiToken.LoadOrCreate(app.Logger);

// Keeps other local processes and other users out. It does nothing against this
// machine's administrator, which is why the API's safety comes from having no
// endpoint that can loosen a restriction, not from this check.
app.Use(async (context, next) =>
{
    // The extension endpoints are exempt: the extension cannot hold the admin-only
    // token, they expose only what is already being enforced, and they are loopback.
    // They contain no endpoint that loosens anything, which is what makes that safe.
    var path = context.Request.Path;
    if (path.StartsWithSegments("/ext"))
    {
        await next(context);
        return;
    }

    if (!ApiToken.IsPresented(context.Request.Headers.Authorization, token))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    await next(context);
});

app.MapEnforcementEndpoints();
app.MapBreakEndpoints();
app.MapPersonalEndpoints();
app.MapInsightEndpoints();
app.MapExtensionEndpoints();

await app.RunAsync();

/// <summary>
/// Lets the personal modules read the trusted clock without referencing it.
/// </summary>
/// <remarks>
/// Deliberately trivial, and deliberately here. The personal assemblies are
/// forbidden from naming anything in the time or enforcement namespaces, so the
/// bridge has to be built in the composition root, which is the one place allowed
/// to see both. Two interfaces that look identical is the price of a boundary the
/// compiler can check.
/// </remarks>
internal sealed class TrustedClockAdapter : FocusTool.Personal.IPersonalClock
{
    private readonly ITrustedClock _clock;

    public TrustedClockAdapter(ITrustedClock clock) => _clock = clock;

    public DateTimeOffset? TryGetNowUtc() => _clock.TryGetNowUtc();
}

/// <summary>
/// A stable, meaningless identifier for this installation, used by the remote store.
/// </summary>
/// <remarks>
/// Random rather than derived from the machine or the user, so the server learns
/// nothing about who or what it is talking to. Kept beside the API token.
/// </remarks>
internal static class DeviceIdentity
{
    public static string LoadOrCreate()
    {
        var path = Path.Combine(Path.GetDirectoryName(EnforcementDatabase.DefaultPath)!, "device-id");

        if (File.Exists(path))
        {
            var existing = File.ReadAllText(path).Trim();
            if (existing.Length >= 8) return existing;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var id = Guid.NewGuid().ToString("N");
        File.WriteAllText(path, id);

        return id;
    }
}

internal static class ApiToken
{
    private static string TokenPath => Path.Combine(
        Path.GetDirectoryName(EnforcementDatabase.DefaultPath)!,
        "api-token");

    public static string LoadOrCreate(ILogger logger)
    {
        var path = TokenPath;

        if (File.Exists(path))
        {
            return File.ReadAllText(path).Trim();
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        File.WriteAllText(path, token);

        logger.LogInformation("Generated a new API token at {Path}.", path);

        return token;
    }

    /// <summary>
    /// Compares in constant time, so a caller cannot learn the token one character
    /// at a time by measuring how long a rejection takes.
    /// </summary>
    public static bool IsPresented(string? authorizationHeader, string expected)
    {
        const string scheme = "Bearer ";

        if (string.IsNullOrEmpty(authorizationHeader)) return false;
        if (!authorizationHeader.StartsWith(scheme, StringComparison.Ordinal)) return false;

        var presented = Encoding.UTF8.GetBytes(authorizationHeader[scheme.Length..]);
        var actual = Encoding.UTF8.GetBytes(expected);

        return CryptographicOperations.FixedTimeEquals(presented, actual);
    }
}

/// <summary>Exposed so integration tests can drive the real host.</summary>
public partial class Program;
