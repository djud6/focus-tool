namespace FocusTool.Enforcement.Persistence;

/// <summary>The one Windows service.</summary>
public sealed record ServiceDefinition(string Name, string DisplayName, string BinaryFileName);

/// <summary>
/// How Focus Tool is installed to stay running: one auto-start service that Windows
/// restarts if it is killed. Mirrored by tools/install/Install-FocusTool.ps1.
/// </summary>
/// <remarks>
/// Light by decision (planning-brief-v3.md). The earlier plan, two services
/// restarting each other, Safe Mode registration and a repair task, made getting
/// around the tool heroic. With breaks as the valve and a one-day uninstall, it only
/// needs to be deliberate and visible: every stop is recorded, see ServiceRunRecorder.
/// </remarks>
public sealed class PersistencePlan
{
    public ServiceDefinition Service { get; } = new("FocusToolSvc", "Focus Tool", "FocusTool.Service.exe");

    /// <summary>
    /// Restart after 1s, 2s, 5s, resetting the count daily. The failure flag is what
    /// makes recovery fire on a forced kill, which by default it does not.
    /// </summary>
    public IReadOnlyList<string> RecoveryCommands(ServiceDefinition service) =>
    [
        $"sc failure {service.Name} reset= 86400 actions= restart/1000/restart/2000/restart/5000",
        $"sc failureflag {service.Name} 1"
    ];

    public string CreateCommand(ServiceDefinition service, string installDirectory)
    {
        var binPath = System.IO.Path.Combine(installDirectory, service.BinaryFileName);
        return $"sc create {service.Name} binPath= \"{binPath}\" start= auto obj= LocalSystem " +
               $"DisplayName= \"{service.DisplayName}\"";
    }
}
