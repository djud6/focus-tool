using System.Text.Json;

namespace FocusTool.Enforcement.Browser;

/// <summary>
/// Reads Edge's own profile files for the extension's state. Pure: the Windows
/// probe finds and reads the files, and hands their text here.
/// </summary>
/// <remarks>
/// Edge keeps each profile's extension state in <c>Secure Preferences</c> or
/// <c>Preferences</c>, under <c>extensions.settings.&lt;id&gt;</c>. Which of the two
/// holds it has moved between versions, so both are read. An extension is enabled
/// when it has no disable reasons: older versions record them as a bitmask and a
/// <c>state</c> of 0 or 1, newer ones as a list.
///
/// An entry must also carry a <c>path</c>. Edge keeps stub entries, holding only a
/// state or a disable reason, for extensions that are not actually installed;
/// checked against a real profile, every installed extension had a path and a
/// manifest and no stub had either. Without this, a stub left behind after removal
/// would read as installed.
///
/// Anything that cannot be parsed is <see cref="InstallProbeResult.Unknown"/>, never
/// NotInstalled, so a format change in a future Edge cannot lock the browser by
/// itself. Check-ins still decide in that case.
/// </remarks>
public static class EdgeProfileSettings
{
    /// <summary>The profile folder names Edge lists in its Local State file.</summary>
    public static IReadOnlyList<string>? ProfileDirectories(string localStateJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(localStateJson);
            if (!doc.RootElement.TryGetProperty("profile", out var profile) ||
                !profile.TryGetProperty("info_cache", out var cache) ||
                cache.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return cache.EnumerateObject().Select(p => p.Name).ToArray();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The extension's state in one profile when it may be installed under any of
    /// <paramref name="extensionIds"/>: from its folder, or from a store. Installed
    /// under one of them is installed.
    /// </summary>
    public static InstallProbeResult ExtensionState(
        string? preferencesJson, string? securePreferencesJson, IEnumerable<string> extensionIds)
    {
        var unknown = false;

        foreach (var id in extensionIds)
        {
            var state = ExtensionState(preferencesJson, securePreferencesJson, id);
            if (state == InstallProbeResult.Installed) return state;
            if (state == InstallProbeResult.Unknown) unknown = true;
        }

        return unknown ? InstallProbeResult.Unknown : InstallProbeResult.NotInstalled;
    }

    /// <summary>The extension's state in one profile, from its two preference files.</summary>
    public static InstallProbeResult ExtensionState(string? preferencesJson, string? securePreferencesJson, string extensionId)
    {
        var sawAFile = false;

        foreach (var json in new[] { securePreferencesJson, preferencesJson })
        {
            if (string.IsNullOrWhiteSpace(json)) continue;

            try
            {
                using var doc = JsonDocument.Parse(json);
                sawAFile = true;

                if (!doc.RootElement.TryGetProperty("extensions", out var extensions) ||
                    !extensions.TryGetProperty("settings", out var settings) ||
                    !settings.TryGetProperty(extensionId, out var entry))
                {
                    continue;
                }

                return IsEnabled(entry) ? InstallProbeResult.Installed : InstallProbeResult.NotInstalled;
            }
            catch (JsonException)
            {
                return InstallProbeResult.Unknown;
            }
        }

        // Both files read and neither mentions it: not installed in this profile.
        return sawAFile ? InstallProbeResult.NotInstalled : InstallProbeResult.Unknown;
    }

    /// <summary>
    /// Combines profiles: installed only if installed in every one. A single profile
    /// without it is a browser without it.
    /// </summary>
    public static InstallProbeResult Combine(IEnumerable<InstallProbeResult> profiles)
    {
        var any = false;
        var unknown = false;

        foreach (var result in profiles)
        {
            any = true;
            if (result == InstallProbeResult.NotInstalled) return InstallProbeResult.NotInstalled;
            if (result == InstallProbeResult.Unknown) unknown = true;
        }

        return !any || unknown ? InstallProbeResult.Unknown : InstallProbeResult.Installed;
    }

    private static bool IsEnabled(JsonElement entry)
    {
        if (!entry.TryGetProperty("path", out _)) return false;

        if (entry.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.Number && state.GetInt32() == 0)
        {
            return false;
        }

        if (entry.TryGetProperty("disable_reasons", out var reasons))
        {
            if (reasons.ValueKind == JsonValueKind.Number && reasons.GetInt64() != 0) return false;
            if (reasons.ValueKind == JsonValueKind.Array && reasons.GetArrayLength() > 0) return false;
        }

        return true;
    }
}
