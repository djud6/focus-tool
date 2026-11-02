using System.Security.Cryptography;
using System.Text;
using FocusTool.Api.Enforcement;
using FocusTool.Api.Insight;
using FocusTool.Api.Personal;
using FocusTool.Core.Storage;
using FocusTool.Enforcement.Storage;
using FocusTool.Time;
using Microsoft.Extensions.Hosting.WindowsServices;

// The uninstaller's last step: take every browser policy value this tool wrote back
// off, and nothing else, then exit. Uses the same list the service writes from, so
// the two cannot drift apart.
if (args.Contains("--revert-policy", StringComparer.OrdinalIgnoreCase))
{
    var registry = new FocusTool.Enforcement.Windows.WindowsPolicyRegistry();
    foreach (var browser in FocusTool.Enforcement.Browser.ManagedBrowser.All)
    {
        FocusTool.Enforcement.PolicyRelease.Release(registry, browser, releaseExtension: true);
        Console.WriteLine($"Removed Focus Tool's policy from {browser.Name}.");
    }

    return;
}

var runningAsService = WindowsServiceHelpers.IsWindowsService();

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // Windows starts a service in System32; its files are beside the executable.
    ContentRootPath = runningAsService ? AppContext.BaseDirectory : null
});

builder.Host.UseWindowsService(options => options.ServiceName = "FocusToolSvc");

// The installed service's settings, written by the installer. In ProgramData, which
// only an administrator can change, rather than beside the executable. Environment
// variables are re-applied afterwards so they still win, which is how the trial and
// one-off runs set the mode.
builder.Configuration.AddJsonFile(
    Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FocusTool",
        "service.json"),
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

// The uninstall wait: one day on the machine's own timer, so it counts offline.
builder.Services.AddSingleton<IUninstallStore>(_ => new SqliteUninstallStore(database));
builder.Services.AddSingleton<UninstallService>();
builder.Services.AddHostedService<UninstallTicker>();

// Breaks: a fixed time with the non-permanent rules lifted, ending on its own.
builder.Services.AddSingleton<IBreakStore>(_ => new SqliteBreakStore(database));
builder.Services.AddSingleton<BreakService>();
builder.Services.AddSingleton<FocusTool.Enforcement.IBreakGate>(services => services.GetRequiredService<BreakService>());
builder.Services.AddHostedService<BreakTicker>();

// Who decides when a rule change's wait is served: the next morning, measured on
// this machine (planning-brief-v3.md). The remote store is retired; any
// FocusTool:Remote settings left in place are ignored.
builder.Services.AddSingleton<IUnlockWaitStore>(_ => new SqliteUnlockWaitStore(database));
builder.Services.AddSingleton<MorningUnlockAuthority>();
builder.Services.AddSingleton<IUnlockAuthority>(services => services.GetRequiredService<MorningUnlockAuthority>());
builder.Services.AddHostedService<UnlockTicker>();
builder.Services.AddSingleton<CommitmentLockService>();
// The commitment lock is not passed in: brief v3 drops the blind code. With it,
// a machine with no code set loosened instantly and a served wait opened a window
// to loosen anything; without it, every loosening waits until the next morning.
builder.Services.AddSingleton(services => new RuleProposalService(
    services.GetRequiredService<IRuleStore>(),
    services.GetRequiredService<IUnlockRequestStore>(),
    services.GetRequiredService<ITrustedClock>(),
    commitmentLock: null,
    services.GetRequiredService<FocusTool.Contracts.Insight.IInsightSink>(),
    services.GetRequiredService<IUnlockAuthority>()));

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
// The installer makes blocking switchable from the app and starts it off. That is
// a loosening with no wait, chosen deliberately while the tool is being tried out;
// a service without the setting enforces whenever its mode says so, as before.
builder.Services.AddSingleton(new FocusTool.Enforcement.EnforcementSwitch(
    enforcementOptions.Mode == FocusTool.Enforcement.Windows.EnforcementMode.Enforce,
    builder.Configuration.GetValue("FocusTool:Enforcement:Switchable", false)
        ? Path.Combine(Path.GetDirectoryName(database.DatabasePath)!, "blocking")
        : null));
// Focus mode: a work session blocks the focus list until its planned end.
builder.Services.AddSingleton(services => new FocusService(
    Path.Combine(Path.GetDirectoryName(database.DatabasePath)!, "focus.json"),
    services.GetRequiredService<IScheduleClock>()));
builder.Services.AddSingleton<FocusTool.Enforcement.IFocusGate>(services => services.GetRequiredService<FocusService>());
builder.Services.AddSingleton<FocusTool.Personal.IWorkSessionListener>(
    services => new FocusSessionBridge(services.GetRequiredService<FocusService>()));
builder.Services.AddSingleton<FocusTool.Enforcement.IPolicyRegistry, FocusTool.Enforcement.Windows.WindowsPolicyRegistry>();
builder.Services.AddSingleton<FocusTool.Enforcement.IProcessController, FocusTool.Enforcement.Windows.WindowsProcessController>();
builder.Services.AddSingleton<FocusTool.Enforcement.IBrowserClassifier, FocusTool.Enforcement.Windows.WindowsBrowserClassifier>();
// Whether the extension, loaded from its folder, is really there. Shared by the
// check-in endpoints and the reconciler.
builder.Services.AddSingleton(services =>
    new FocusTool.Enforcement.Browser.ExtensionLiveness(services.GetRequiredService<IMonotonicClock>()));
// When each browser's extension last fetched the plan, for /status. Display only.
builder.Services.AddSingleton<ExtensionSeen>();
builder.Services.AddSingleton<FocusTool.Enforcement.Browser.IExtensionInstallProbe,
    FocusTool.Enforcement.Windows.ChromiumProfileExtensionProbe>();

builder.Services.AddSingleton(services => new FocusTool.Enforcement.EnforcementReconciler(
    services.GetRequiredService<FocusTool.Enforcement.IPolicyRegistry>(),
    services.GetRequiredService<FocusTool.Enforcement.IProcessController>(),
    services.GetRequiredService<FocusTool.Enforcement.IBrowserClassifier>(),
    services.GetRequiredService<FocusTool.Contracts.Insight.IInsightSink>(),
    services.GetRequiredService<FocusTool.Enforcement.Browser.ExtensionLiveness>(),
    services.GetRequiredService<FocusTool.Enforcement.Browser.IExtensionInstallProbe>()));
builder.Services.AddHostedService<FocusTool.Enforcement.Windows.EnforcementLoop>();

// Light hardening (planning-brief-v3.md): as an installed service, every stop that is
// not Windows shutting down leaves a mark. Not when run by hand or by the trial, where
// stopping is the point.
if (runningAsService)
{
    var stopReason = new ServiceStopReason();
    builder.Services.AddSingleton(stopReason);
    builder.Services.AddSingleton<IHostLifetime, RecordingServiceLifetime>();
    builder.Services.AddHostedService(services => new ServiceRunRecorder(
        Path.Combine(Path.GetDirectoryName(database.DatabasePath)!, "service-running"),
        stopReason,
        enforcementOptions.Mode == FocusTool.Enforcement.Windows.EnforcementMode.Enforce,
        services.GetRequiredService<FocusTool.Contracts.Insight.IInsightSink>(),
        services.GetRequiredService<IScheduleClock>()));
}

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
builder.Services.AddSingleton<FocusTool.Personal.IRecurringEventStore>(
    _ => new FocusTool.Personal.Storage.SqliteRecurringEventStore(personalDatabase));
builder.Services.AddSingleton<FocusTool.Personal.IPlanStore>(
    _ => new FocusTool.Personal.Storage.SqlitePlanStore(personalDatabase));

// Intake asks each extractor in registration order and uses the first that can read
// the request. The AI reader comes first but only reads when a key is set; the line
// reader stays last, so a plain list still works offline or without a key, and the
// AI reader falls back to it when the model cannot be reached.
//
// The provider, model and key sit beside the personal database:
// ProgramData\FocusTool\ai-intake.json when installed, and wherever a trial or test put
// the database otherwise, so neither ever touches the real one.
var aiIntake = new FocusTool.Personal.Ai.AiIntakeStore(
    builder.Configuration["FocusTool:AiIntakePath"]
    ?? Path.Combine(
        Path.GetDirectoryName(Path.GetFullPath(personalDatabase.DatabasePath))!,
        FocusTool.Personal.Ai.AiIntakeStore.FileName));
builder.Services.AddSingleton(aiIntake);
builder.Services.AddSingleton<FocusTool.Personal.IAiIntakeSettings>(aiIntake);
builder.Services.AddSingleton<FocusTool.Personal.LineTaskExtractor>();
builder.Services.AddSingleton<FocusTool.Personal.ITaskExtractor>(services => new FocusTool.Personal.Ai.AiTaskExtractor(
    aiIntake,
    services.GetRequiredService<FocusTool.Personal.LineTaskExtractor>(),
    services.GetRequiredService<FocusTool.Personal.IPersonalClock>(),
    new HttpClient(),
    logger: services.GetService<ILogger<FocusTool.Personal.Ai.AiTaskExtractor>>()));
builder.Services.AddSingleton<FocusTool.Personal.ITaskExtractor>(
    services => services.GetRequiredService<FocusTool.Personal.LineTaskExtractor>());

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
app.MapFocusEndpoints();
app.MapPersonalEndpoints();
app.MapPlanningEndpoints();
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

    // Falls back to the machine clock while trusted time is unavailable, which is
    // ordinary after a boot or offline. Nothing personal gates a restriction, so a
    // wrong clock here costs a mislabelled timestamp, whereas no time at all made a
    // pomodoro start with no start and finish the moment it began.
    public DateTimeOffset? TryGetNowUtc() => _clock.TryGetNowUtc() ?? DateTimeOffset.UtcNow;
}

/// <summary>Starts the focus block when a pomodoro work session starts.</summary>
/// <remarks>Here for the same reason as the clock adapter: only this assembly sees both sides.</remarks>
internal sealed class FocusSessionBridge : FocusTool.Personal.IWorkSessionListener
{
    private readonly FocusService _focus;

    public FocusSessionBridge(FocusService focus) => _focus = focus;

    public void WorkStarted(int plannedMinutes) => _focus.StartBlock(plannedMinutes);
}

/// <summary>
/// The Windows service lifetime, telling a stop someone asked for apart from Windows
/// shutting down, which only this hears.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class RecordingServiceLifetime : WindowsServiceLifetime
{
    private readonly ServiceStopReason _reason;

    public RecordingServiceLifetime(
        IHostEnvironment environment,
        IHostApplicationLifetime applicationLifetime,
        ILoggerFactory loggerFactory,
        Microsoft.Extensions.Options.IOptions<HostOptions> optionsAccessor,
        Microsoft.Extensions.Options.IOptions<WindowsServiceLifetimeOptions> windowsServiceOptionsAccessor,
        ServiceStopReason reason)
        : base(environment, applicationLifetime, loggerFactory, optionsAccessor, windowsServiceOptionsAccessor) =>
        _reason = reason;

    protected override void OnStop()
    {
        _reason.StopRequested();
        base.OnStop();
    }

    protected override void OnShutdown()
    {
        _reason.SystemShuttingDown();
        base.OnShutdown();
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
