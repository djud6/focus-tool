using System.Diagnostics;
using FocusTool.Api.Enforcement;
using FocusTool.Contracts.Insight;
using FocusTool.Core.Storage;
using FocusTool.Enforcement.Storage;
using FocusTool.Time;
using Microsoft.Data.Sqlite;

// A test composition root. It registers no enforcer, Windows adapter, service,
// rule store or background ticker. Only the production breaks API and store run.
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:47811");
var directory = Path.Combine(Path.GetTempPath(), "followthrough-ui-review-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
var database = new EnforcementDatabase(Path.Combine(directory, "review.db"));
await database.InitialiseAsync();
builder.Services.AddSingleton(database);
builder.Services.AddSingleton<ReviewClock>();
builder.Services.AddSingleton<IMonotonicClock>(s => s.GetRequiredService<ReviewClock>());
builder.Services.AddSingleton<IScheduleClock>(s => s.GetRequiredService<ReviewClock>());
builder.Services.AddSingleton<ITrustedClock>(s => s.GetRequiredService<ReviewClock>());
builder.Services.AddSingleton<IBreakStore>(_ => new SqliteBreakStore(database));
builder.Services.AddSingleton<IInsightSink, ReviewSink>();
builder.Services.AddSingleton<BreakService>();
var app = builder.Build();
app.Use(async (context, next) => {
    if (context.Request.Headers.Authorization != "Bearer review-only") { context.Response.StatusCode = 401; return; }
    await next(context);
});
app.MapBreakEndpoints();
app.MapPost("/__review/advance/{seconds:int}", (int seconds, ReviewClock clock) => {
    if (seconds < 0 || seconds > 172800) return Results.BadRequest();
    clock.Advance(seconds);
    return Results.NoContent();
});
app.MapPost("/__review/stop", (HttpContext context, IHostApplicationLifetime lifetime) => {
    context.Response.OnCompleted(() => { lifetime.StopApplication(); return Task.CompletedTask; });
    return Results.NoContent();
});
app.Lifetime.ApplicationStopped.Register(() => {
    SqliteConnection.ClearAllPools();
    try { Directory.Delete(directory, recursive: true); } catch { /* temporary review data */ }
});
await app.RunAsync();

sealed class ReviewClock : IMonotonicClock, IScheduleClock, ITrustedClock {
    private readonly Stopwatch _timer = Stopwatch.StartNew();
    private readonly DateTimeOffset _start = DateTimeOffset.UtcNow;
    private long _extraTicks;
    public long Ticks => TimeSpan.FromSeconds(100).Ticks + _timer.Elapsed.Ticks + Interlocked.Read(ref _extraTicks);
    public void Advance(int seconds) => Interlocked.Add(ref _extraTicks, TimeSpan.FromSeconds(seconds).Ticks);
    public DateTimeOffset? TryGetNowUtc() => _start + _timer.Elapsed + TimeSpan.FromTicks(Interlocked.Read(ref _extraTicks));
    public ScheduleReading Now() => new(TryGetNowUtc()!.Value, true);
    public TrustedTimeStatus Status => new() { State = TrustedTimeState.Trusted, NowUtc = TryGetNowUtc() };
    public Task<TrustedTimeStatus> SynchroniseAsync(CancellationToken cancellationToken = default) => Task.FromResult(Status);
}
sealed class ReviewSink : IInsightSink {
    public ValueTask RecordAsync(InsightEvent insightEvent, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
}
