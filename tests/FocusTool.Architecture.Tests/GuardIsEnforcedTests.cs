using System.Diagnostics;

namespace FocusTool.Architecture.Tests;

/// <summary>
/// Proves that a banned reference actually fails a build.
/// </summary>
/// <remarks>
/// Without this test the whole separation guard rots the first time someone adds
/// a suppression, lowers the severity, or drops the analyzer package. Every other
/// test in this project asserts that the current code obeys the rule. This one
/// asserts that breaking the rule is still punished.
///
/// It builds a throwaway project that imports the repository's real
/// Directory.Build.props and copies its real .editorconfig, so it exercises the
/// actual wiring rather than a reconstruction of it.
/// </remarks>
public class GuardIsEnforcedTests
{
    [Fact]
    public async Task UsingABannedSymbolFailsTheBuild()
    {
        var repoRoot = AssemblyGraph.RepoRoot();
        var fixtureDir = Path.Combine(Path.GetTempPath(), "focus-tool-guard-" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(fixtureDir);

        try
        {
            // Import the real props rather than copying them, so a change to the
            // real wiring is immediately reflected here.
            await File.WriteAllTextAsync(
                Path.Combine(fixtureDir, "Directory.Build.props"),
                $"""
                 <Project>
                   <Import Project="{Path.Combine(repoRoot, "src", "Directory.Build.props")}" />
                 </Project>
                 """);

            File.Copy(
                Path.Combine(repoRoot, ".editorconfig"),
                Path.Combine(fixtureDir, ".editorconfig"));

            await File.WriteAllTextAsync(
                Path.Combine(fixtureDir, "GuardFixture.csproj"),
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Library</OutputType>
                    <EnableDefaultItems>true</EnableDefaultItems>
                  </PropertyGroup>
                </Project>
                """);

            // A stand-in for a real cross-boundary reference. Using a base class
            // library type keeps the fixture independent of our own assemblies,
            // so this test measures the analyzer wiring and nothing else.
            await File.WriteAllTextAsync(
                Path.Combine(fixtureDir, "BannedSymbols.txt"),
                "T:System.Console; stand-in for a banned cross-boundary reference\r\n");

            await File.WriteAllTextAsync(
                Path.Combine(fixtureDir, "Violation.cs"),
                """
                namespace GuardFixture;

                public static class Violation
                {
                    public static void Go() => System.Console.WriteLine("this must not compile");
                }
                """);

            var (exitCode, output) = await RunDotnetBuildAsync(fixtureDir);

            Assert.False(
                exitCode == 0,
                "The build succeeded, so the banned-symbol guard is not being enforced. "
                + "Check that the analyzer package is still referenced in src/Directory.Build.props, "
                + "that RS0030 is still an error in .editorconfig, and that nothing has added a NoWarn.\n\n"
                + output);

            Assert.Contains("RS0030", output, StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(fixtureDir, recursive: true); } catch { /* best effort */ }
        }
    }

    private static async Task<(int ExitCode, string Output)> RunDotnetBuildAsync(string workingDirectory)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        startInfo.ArgumentList.Add("build");
        startInfo.ArgumentList.Add("--nologo");
        startInfo.ArgumentList.Add("-v");
        startInfo.ArgumentList.Add("minimal");

        // Keep the fixture out of the repository's own artifact and package
        // directories so a failed run leaves nothing behind.
        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start 'dotnet'.");

        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();

        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        await process.WaitForExitAsync(timeout.Token);

        return (process.ExitCode, await stdout + await stderr);
    }
}
