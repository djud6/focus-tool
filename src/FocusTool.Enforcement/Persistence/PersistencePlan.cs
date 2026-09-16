using System.Collections.Immutable;

namespace FocusTool.Enforcement.Persistence;

/// <summary>One Windows service the tool installs.</summary>
public sealed record ServiceDefinition(string Name, string DisplayName, string BinaryFileName)
{
    /// <summary>The SafeBoot subkeys that let this service run in Safe Mode.</summary>
    /// <remarks>
    /// Both Minimal and Network, so a Safe Mode boot of either kind still starts
    /// enforcement. Safe Mode is the classic one-click bypass, because third-party
    /// services normally do not start there; these keys close it. This does not make
    /// the machine boot into Safe Mode, it only means enforcement survives if it does.
    /// </remarks>
    public ImmutableArray<string> SafeBootKeys =>
    [
        $@"SYSTEM\CurrentControlSet\Control\SafeBoot\Minimal\{Name}",
        $@"SYSTEM\CurrentControlSet\Control\SafeBoot\Network\{Name}"
    ];
}

/// <summary>
/// The persistence design as data: two services that guard each other, their
/// recovery actions, Safe Boot registration, and a scheduled-task backstop.
/// </summary>
/// <remarks>
/// Data plus command generation, so the exact service control commands are asserted
/// in a test rather than discovered when an install goes wrong on the VM. Actually
/// running them needs an elevated prompt, which the install script does.
///
/// The shape, from the brief: two services rather than a service and a helper, because
/// only a service gets recovery actions, Safe Mode registration, and session-0
/// isolation. Each watches the other and restarts it, so killing one is undone within
/// the agreed five seconds. The scheduled task is the only thing that recovers from
/// both being killed at the same instant, and its bound is sixty seconds, not five,
/// which the brief states plainly rather than pretending otherwise.
/// </remarks>
public sealed class PersistencePlan
{
    public ServiceDefinition Service { get; } = new(
        "FocusToolSvc", "Focus Tool", "FocusTool.Service.exe");

    public ServiceDefinition Watchdog { get; } = new(
        "FocusToolWatchdog", "Focus Tool Watchdog", "FocusTool.Watchdog.exe");

    public string RepairTaskName => "FocusToolRepair";

    public string RepairBinaryFileName => "FocusTool.Repair.exe";

    public IEnumerable<ServiceDefinition> Services => [Service, Watchdog];

    /// <summary>
    /// The recovery actions for a service: restart after 1s, 2s, then 5s, with the day
    /// reset window.
    /// </summary>
    /// <remarks>
    /// The failure flag is the important half. By default recovery runs only on an
    /// unexpected termination, but Task Manager's End Task is a forced kill that the
    /// service control manager sees as a crash, so with the flag set recovery fires for
    /// exactly the bypass this is meant to survive.
    /// </remarks>
    public IReadOnlyList<string> RecoveryCommands(ServiceDefinition service) =>
    [
        $"sc failure {service.Name} reset= 86400 actions= restart/1000/restart/2000/restart/5000",
        $"sc failureflag {service.Name} 1"
    ];

    /// <summary>The command that creates a service, auto-start, running as LocalSystem.</summary>
    public string CreateCommand(ServiceDefinition service, string installDirectory)
    {
        var binPath = System.IO.Path.Combine(installDirectory, service.BinaryFileName);
        return $"sc create {service.Name} binPath= \"{binPath}\" start= auto obj= LocalSystem " +
               $"DisplayName= \"{service.DisplayName}\"";
    }
}
