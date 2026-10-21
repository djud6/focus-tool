using FocusTool.Enforcement.Persistence;

namespace FocusTool.Enforcement.Tests;

public class PersistencePlanTests
{
    private readonly PersistencePlan _plan = new();

    [Fact]
    public void ThereIsOneService()
    {
        Assert.Equal("FocusToolSvc", _plan.Service.Name);
        Assert.Equal("FocusTool.Service.exe", _plan.Service.BinaryFileName);
    }

    [Fact]
    public void TheCreateCommandIsAutoStartAndLocalSystem()
    {
        var command = _plan.CreateCommand(_plan.Service, @"C:\Program Files\FocusTool");

        Assert.Contains("start= auto", command);
        Assert.Contains("obj= LocalSystem", command);
        Assert.Contains(@"C:\Program Files\FocusTool\FocusTool.Service.exe", command);
    }

    /// <summary>
    /// The failure flag is what makes recovery fire on a forced kill, which by default
    /// it does not. Without it the service-control recovery leg does nothing against the
    /// exact bypass it exists for.
    /// </summary>
    [Fact]
    public void RecoveryCommandsSetTheFailureFlag()
    {
        var commands = _plan.RecoveryCommands(_plan.Service);

        Assert.Contains(commands, c => c.Contains("failureflag FocusToolSvc 1"));
        Assert.Contains(commands, c => c.Contains("restart/1000/restart/2000/restart/5000"));
    }
}
