using System.Security.Cryptography;
using System.Text;
using FocusTool.Api.Enforcement;
using FocusTool.Core.Storage;
using FocusTool.Enforcement.Storage;
using FocusTool.Time;

var builder = WebApplication.CreateBuilder(args);

// Loopback only, on a fixed port so the UI and the contract agree without
// discovery. Binding anything else would put the rules on the network.
builder.WebHost.UseUrls("http://127.0.0.1:47810");

var database = new EnforcementDatabase(
    builder.Configuration["FocusTool:DatabasePath"] ?? EnforcementDatabase.DefaultPath);

builder.Services.AddSingleton(database);

builder.Services.AddSingleton<ITimeAnchorStore>(_ => new SqliteTimeAnchorStore(database));

builder.Services.AddSingleton<ITrustedClock>(services => new TrustedClock(
    TimeSourceDefaults.Create(),
    new InterruptTimeClock(),
    services.GetRequiredService<ITimeAnchorStore>()));

builder.Services.AddSingleton<IRuleStore>(services =>
    new SqliteRuleStore(database, services.GetRequiredService<ITrustedClock>()));

builder.Services.AddSingleton<IUnlockRequestStore>(_ => new SqliteUnlockRequestStore(database));

builder.Services.AddSingleton<RuleProposalService>();

builder.Services.AddHostedService<TrustedTimeTicker>();

var app = builder.Build();

await database.InitialiseAsync();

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
    if (!ApiToken.IsPresented(context.Request.Headers.Authorization, token))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    await next(context);
});

app.MapEnforcementEndpoints();

await app.RunAsync();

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
