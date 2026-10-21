using System.Runtime.Versioning;
using FocusTool.Enforcement.Browser;
using Microsoft.Win32;

namespace FocusTool.Enforcement.Windows;

/// <summary>
/// Checks every Windows account's Edge profiles for the extension.
/// </summary>
/// <remarks>
/// Every account, because the browser policy is machine-wide: a second Windows
/// account whose Edge lacks the extension would otherwise be an unfiltered browser
/// on the same machine. Accounts that have never opened Edge have no Edge folder
/// and are skipped.
///
/// The service runs as LocalSystem, so its own profile folder is not the user's.
/// Accounts are found from the registry's profile list instead.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class ChromiumProfileExtensionProbe : IExtensionInstallProbe
{
    private const string ProfileList = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList";

    public InstallProbeResult Probe() => Probe(ManagedBrowser.Edge);

    /// <remarks>
    /// Edge and Chrome keep the same profile settings format, being both Chromium, so
    /// one reader serves both; only the folder differs.
    /// </remarks>
    public InstallProbeResult Probe(ManagedBrowser browser)
    {
        ArgumentNullException.ThrowIfNull(browser);

        var results = new List<InstallProbeResult>();

        foreach (var userData in UserDataFolders(browser))
        {
            var localState = TryRead(Path.Combine(userData, "Local State"));
            if (localState is null) continue;

            var profiles = EdgeProfileSettings.ProfileDirectories(localState);
            if (profiles is null)
            {
                results.Add(InstallProbeResult.Unknown);
                continue;
            }

            foreach (var profile in profiles)
            {
                var folder = Path.Combine(userData, profile);
                if (!Directory.Exists(folder)) continue;

                results.Add(EdgeProfileSettings.ExtensionState(
                    TryRead(Path.Combine(folder, "Preferences")),
                    TryRead(Path.Combine(folder, "Secure Preferences")),
                    ExtensionIdentity.UnpackedId));
            }
        }

        return EdgeProfileSettings.Combine(results);
    }

    private static IEnumerable<string> UserDataFolders(ManagedBrowser browser)
    {
        using var list = Registry.LocalMachine.OpenSubKey(ProfileList);
        if (list is null) yield break;

        foreach (var sid in list.GetSubKeyNames())
        {
            // S-1-5-21 is a real account; the rest are system and service accounts.
            if (!sid.StartsWith("S-1-5-21-", StringComparison.Ordinal)) continue;

            using var entry = list.OpenSubKey(sid);
            if (entry?.GetValue("ProfileImagePath") is not string home) continue;

            var userData = Path.Combine(Environment.ExpandEnvironmentVariables(home),
                "AppData", "Local", browser.UserDataPath);

            if (Directory.Exists(userData)) yield return userData;
        }
    }

    private static string? TryRead(string path)
    {
        try
        {
            // Edge may have the file open; share everything so reading never blocks it.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
