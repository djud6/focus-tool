using FocusTool.Enforcement.Browser;

namespace FocusTool.Enforcement.Tests;

public class EdgeProfileSettingsTests
{
    private const string Id = ExtensionIdentity.UnpackedId;

    private static string Prefs(string entry) =>
        $$"""{ "extensions": { "settings": { "{{Id}}": {{entry}}, "otherextensionidxxxxxxxxxxxxxxxx": {} } } }""";

    private const string WithoutIt = """{ "extensions": { "settings": { "otherextensionidxxxxxxxxxxxxxxxx": {} } } }""";

    [Fact]
    public void ReadsTheProfilesEdgeKnowsAbout()
    {
        const string localState = """{ "profile": { "info_cache": { "Default": {}, "Profile 1": {} } } }""";

        Assert.Equal(["Default", "Profile 1"], EdgeProfileSettings.ProfileDirectories(localState));
        Assert.Null(EdgeProfileSettings.ProfileDirectories("not json"));
        Assert.Null(EdgeProfileSettings.ProfileDirectories("{}"));
    }

    [Theory]
    [InlineData("""{ "path": "C:\\x", "location": 4 }""")]
    [InlineData("""{ "path": "x", "state": 1, "disable_reasons": 0 }""")]
    [InlineData("""{ "path": "x", "disable_reasons": [] }""")]
    public void AnEntryWithNoDisableReasonsIsInstalled(string entry)
    {
        Assert.Equal(InstallProbeResult.Installed, EdgeProfileSettings.ExtensionState(null, Prefs(entry), Id));
    }

    [Theory]
    [InlineData("""{ "path": "x", "state": 0 }""")]
    [InlineData("""{ "path": "x", "disable_reasons": 1 }""")]
    [InlineData("""{ "path": "x", "disable_reasons": [ 8192 ] }""")]
    [InlineData("""{ "state": 1 }""")] // A stub: no path, so not actually installed.
    public void ADisabledEntryIsNotInstalled(string entry)
    {
        Assert.Equal(InstallProbeResult.NotInstalled, EdgeProfileSettings.ExtensionState(Prefs(entry), null, Id));
    }

    [Fact]
    public void EitherFileMayHoldIt()
    {
        Assert.Equal(InstallProbeResult.Installed, EdgeProfileSettings.ExtensionState(Prefs("""{ "path": "x" }"""), WithoutIt, Id));
        Assert.Equal(InstallProbeResult.Installed, EdgeProfileSettings.ExtensionState(WithoutIt, Prefs("""{ "path": "x" }"""), Id));
    }

    [Fact]
    public void AbsentFromBothFilesIsNotInstalled()
    {
        Assert.Equal(InstallProbeResult.NotInstalled, EdgeProfileSettings.ExtensionState(WithoutIt, WithoutIt, Id));
    }

    [Fact]
    public void UnreadableOrMalformedFilesAreUnknownNeverNotInstalled()
    {
        // So a format change in a future Edge cannot lock the browser by itself.
        Assert.Equal(InstallProbeResult.Unknown, EdgeProfileSettings.ExtensionState(null, null, Id));
        Assert.Equal(InstallProbeResult.Unknown, EdgeProfileSettings.ExtensionState("{ broken", null, Id));
    }

    [Fact]
    public void OneProfileWithoutItMeansNotInstalled()
    {
        Assert.Equal(InstallProbeResult.NotInstalled, EdgeProfileSettings.Combine(
            [InstallProbeResult.Installed, InstallProbeResult.NotInstalled, InstallProbeResult.Unknown]));
        Assert.Equal(InstallProbeResult.Installed, EdgeProfileSettings.Combine(
            [InstallProbeResult.Installed, InstallProbeResult.Installed]));
        Assert.Equal(InstallProbeResult.Unknown, EdgeProfileSettings.Combine(
            [InstallProbeResult.Installed, InstallProbeResult.Unknown]));
        Assert.Equal(InstallProbeResult.Unknown, EdgeProfileSettings.Combine([]));
    }
}
