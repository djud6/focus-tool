using FocusTool.Time;

namespace FocusTool.Time.Tests;

/// <summary>A monotonic clock the test drives by hand.</summary>
internal sealed class FakeMonotonicClock : IMonotonicClock
{
    public long Ticks { get; private set; }

    public void Advance(TimeSpan by) => Ticks += by.Ticks;

    /// <summary>Simulates a reboot, which resets the counter to near zero.</summary>
    public void Reboot() => Ticks = 0;
}

internal sealed class FakeTimeSource : ITimeSource
{
    private readonly Func<DateTimeOffset?> _read;

    private FakeTimeSource(string name, bool isAuthenticated, Func<DateTimeOffset?> read)
    {
        Name = name;
        IsAuthenticated = isAuthenticated;
        _read = read;
    }

    public string Name { get; }

    public bool IsAuthenticated { get; }

    public int CallCount { get; private set; }

    public static FakeTimeSource Reporting(string name, DateTimeOffset utc, bool authenticated = false) =>
        new(name, authenticated, () => utc);

    public static FakeTimeSource Unreachable(string name, bool authenticated = false) =>
        new(name, authenticated, () => null);

    public static FakeTimeSource Throwing(string name, bool authenticated = false) =>
        new(name, authenticated, () => throw new HttpRequestException("simulated network failure"));

    /// <summary>A source whose answer the test can change between synchronisations.</summary>
    public static FakeTimeSource Mutable(string name, Func<DateTimeOffset?> read, bool authenticated = false) =>
        new(name, authenticated, read);

    public Task<DateTimeOffset?> GetUtcAsync(CancellationToken cancellationToken = default)
    {
        CallCount++;
        return Task.FromResult(_read());
    }
}

internal sealed class InMemoryTimeAnchorStore : ITimeAnchorStore
{
    public DateTimeOffset? HighWaterUtc { get; private set; }

    public int SaveCount { get; private set; }

    public InMemoryTimeAnchorStore(DateTimeOffset? seed = null) => HighWaterUtc = seed;

    public Task<DateTimeOffset?> LoadHighWaterUtcAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(HighWaterUtc);

    public Task SaveHighWaterUtcAsync(DateTimeOffset highWaterUtc, CancellationToken cancellationToken = default)
    {
        HighWaterUtc = highWaterUtc;
        SaveCount++;
        return Task.CompletedTask;
    }
}
