namespace FocusTool.Enforcement.Tests;

public sealed class EnforcementSwitchTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "focus-switch-" + Guid.NewGuid());
    private string StatePath => Path.Combine(_dir, "blocking");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void AnUnswitchableServiceEnforcesWheneverItsModeAllows()
    {
        Assert.True(new EnforcementSwitch(allowed: true).Enabled);
        Assert.False(new EnforcementSwitch(allowed: false).Enabled);
        Assert.False(new EnforcementSwitch(allowed: true).Switchable);
    }

    [Fact]
    public void AFreshInstallStartsOff()
    {
        var blocking = new EnforcementSwitch(allowed: true, StatePath);

        Assert.True(blocking.Switchable);
        Assert.False(blocking.Enabled);
    }

    [Fact]
    public void TheChoiceSurvivesARestart()
    {
        new EnforcementSwitch(allowed: true, StatePath).Set(true);

        Assert.True(new EnforcementSwitch(allowed: true, StatePath).Enabled);
    }

    [Fact]
    public void ADamagedStateFileReadsAsOff()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(StatePath, "garbage");

        Assert.False(new EnforcementSwitch(allowed: true, StatePath).Enabled);
    }

    [Fact]
    public void AServiceNotAllowedToEnforceCannotBeSwitchedOn()
    {
        var blocking = new EnforcementSwitch(allowed: false, StatePath);

        Assert.False(blocking.Switchable);
        Assert.Throws<InvalidOperationException>(() => blocking.Set(true));
        Assert.False(blocking.Enabled);
    }

    [Fact]
    public void FlippingTheSwitchWakesWhoeverIsWaiting()
    {
        var blocking = new EnforcementSwitch(allowed: true, StatePath);
        var changed = blocking.Changed;

        Assert.False(changed.IsCompleted);
        blocking.Set(true);

        Assert.True(changed.IsCompleted);
        Assert.False(blocking.Changed.IsCompleted);
    }
}
