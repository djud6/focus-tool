using System.Collections.Immutable;
using System.Text.Json;
using FocusTool.Core.Rules;
using FocusTool.Enforcement;
using FocusTool.Time;

namespace FocusTool.Api.Enforcement;

/// <summary>The focus list, and the block a work session puts on it.</summary>
/// <remarks>
/// Starting a work session blocks everything on the list until the session's planned
/// end. Ending the session early does not end the block: otherwise abandoning would be
/// a one-click way back to whatever the list holds. The list is copied when the block
/// starts, so taking something off it mid-session changes the next session, not this one.
///
/// Times are on the schedule clock, like every window, so a block holds offline. Kept
/// in a small file beside the database, read once at start.
/// </remarks>
public sealed class FocusService : IFocusGate
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _path;
    private readonly IScheduleClock _clock;
    private readonly object _gate = new();
    private FocusState _state;
    private TaskCompletionSource _changed = NewSignal();

    public FocusService(string path, IScheduleClock clock)
    {
        _path = path;
        _clock = clock;
        _state = Load(path);
    }

    public FocusState Current
    {
        get { lock (_gate) return _state; }
    }

    public Task Changed
    {
        get { lock (_gate) return _changed.Task; }
    }

    /// <summary>Replaces the list. Returns a problem to show, or null when saved.</summary>
    public string? SetList(IEnumerable<string> patterns)
    {
        var cleaned = patterns
            .Select(p => p.Trim().ToLowerInvariant())
            .Where(p => p.Length > 0)
            .Distinct()
            .ToImmutableArray();

        if (cleaned.Length > 100) return "A focus list holds at most 100 entries.";

        // Each entry is built as the rule it will become, so one the rules would refuse
        // is refused here rather than failing every enforcement cycle mid-session.
        foreach (var pattern in cleaned)
        {
            if (pattern.Length > 2048 || pattern.Any(char.IsWhiteSpace)) return $"\"{pattern}\" is not a site or app name.";
            try
            {
                ToRule(pattern);
            }
            catch (ArgumentException)
            {
                return $"\"{pattern}\" is not a site or app name.";
            }
        }

        lock (_gate)
        {
            _state = _state with { Patterns = cleaned };
            Save();
        }

        return null;
    }

    /// <summary>A work session started: block the list until its planned end.</summary>
    /// <remarks>
    /// A block already running is only ever extended, never cut short, by a new start.
    /// </remarks>
    public void StartBlock(int plannedMinutes)
    {
        var now = _clock.Now().Utc;
        var until = now.AddMinutes(plannedMinutes);

        TaskCompletionSource fired;
        lock (_gate)
        {
            if (_state.Patterns.IsEmpty) return;

            var running = _state.ActiveUntilUtc is { } current && current > now;
            _state = _state with
            {
                ActiveUntilUtc = running && _state.ActiveUntilUtc > until ? _state.ActiveUntilUtc : until,
                ActivePatterns = running ? _state.ActivePatterns.Union(_state.Patterns).ToImmutableArray() : _state.Patterns
            };
            Save();

            fired = _changed;
            _changed = NewSignal();
        }

        fired.TrySetResult();
    }

    public DateTimeOffset? ActiveUntilUtc(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            return _state.ActiveUntilUtc is { } until && until > nowUtc ? until : null;
        }
    }

    public RuleSet Apply(RuleSet rules, DateTimeOffset nowUtc)
    {
        ImmutableArray<string> patterns;
        lock (_gate)
        {
            if (_state.ActiveUntilUtc is not { } until || until <= nowUtc) return rules;
            patterns = _state.ActivePatterns;
        }

        foreach (var pattern in patterns)
        {
            rules = rules.With(ToRule(pattern));
        }

        return rules;
    }

    private static Rule ToRule(string pattern) => new(
        $"focus:{pattern}",
        pattern.EndsWith(".exe", StringComparison.Ordinal) ? RuleKind.Application : RuleKind.Website,
        pattern,
        RuleTier.Blocked);

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(_state, Json));
    }

    // A missing or damaged file is an empty list and no block. Losing a running block
    // to a damaged file is acceptable: the next session starts a new one.
    private static FocusState Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<FocusState>(File.ReadAllText(path), Json) is { } state)
            {
                return state with
                {
                    Patterns = state.Patterns.IsDefault ? [] : state.Patterns,
                    ActivePatterns = state.ActivePatterns.IsDefault ? [] : state.ActivePatterns
                };
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
        }

        return FocusState.Empty;
    }

    private static TaskCompletionSource NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}

public sealed record FocusState(
    ImmutableArray<string> Patterns,
    DateTimeOffset? ActiveUntilUtc,
    ImmutableArray<string> ActivePatterns)
{
    public static FocusState Empty { get; } = new([], null, []);
}
