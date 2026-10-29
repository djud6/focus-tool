namespace FocusTool.Enforcement;

/// <summary>Whether this service is blocking right now.</summary>
/// <remarks>
/// Two layers. The configured mode says whether this service may enforce at all; a
/// development run never can. On top of that, an installed service can be given a
/// state file, and then blocking is on only while that file says so, which is what
/// the app's on/off switch flips. The installer starts it off, so installing changes
/// nothing until blocking is deliberately switched on.
///
/// Lives here rather than beside the Windows options so the API can report and flip
/// it without referencing platform code. A status line that claims protection that
/// is not there is worse than no status line, so <see cref="Enabled"/> is the one
/// answer both the loop and the status endpoint read.
/// </remarks>
public sealed class EnforcementSwitch
{
    private readonly bool _allowed;
    private readonly string? _statePath;
    private readonly object _gate = new();
    private bool _on;
    private TaskCompletionSource _changed = NewSignal();

    /// <param name="allowed">Whether the configured mode lets this service enforce at all.</param>
    /// <param name="statePath">
    /// Where the on/off choice is kept, or null for a service that cannot be switched,
    /// which then enforces whenever it is allowed to, as before.
    /// </param>
    public EnforcementSwitch(bool allowed, string? statePath = null)
    {
        _allowed = allowed;
        _statePath = statePath;
        _on = statePath is null || ReadState(statePath);
    }

    /// <summary>Whether blocking is in force now.</summary>
    public bool Enabled
    {
        get { lock (_gate) return _allowed && _on; }
    }

    /// <summary>Whether the app may turn blocking on and off.</summary>
    public bool Switchable => _allowed && _statePath is not null;

    /// <summary>Completes the next time the switch is flipped, so the loop can act at once.</summary>
    public Task Changed
    {
        get { lock (_gate) return _changed.Task; }
    }

    /// <summary>Turns blocking on or off, and remembers it across restarts.</summary>
    /// <exception cref="InvalidOperationException">This service cannot be switched.</exception>
    public void Set(bool on)
    {
        if (!Switchable) throw new InvalidOperationException("This service's blocking cannot be switched.");

        TaskCompletionSource fired;
        lock (_gate)
        {
            if (_on == on) return;

            Directory.CreateDirectory(Path.GetDirectoryName(_statePath!)!);
            File.WriteAllText(_statePath!, on ? "on" : "off");
            _on = on;

            fired = _changed;
            _changed = NewSignal();
        }

        fired.TrySetResult();
    }

    // Anything but an explicit "on" is off: a missing or damaged file must never be
    // read as permission to start blocking.
    private static bool ReadState(string path)
    {
        try
        {
            return File.Exists(path) && File.ReadAllText(path).Trim() == "on";
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static TaskCompletionSource NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}
