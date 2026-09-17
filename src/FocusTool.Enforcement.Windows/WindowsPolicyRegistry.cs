using System.Runtime.Versioning;
using FocusTool.Enforcement;
using FocusTool.Enforcement.Browser;
using Microsoft.Win32;

namespace FocusTool.Enforcement.Windows;

/// <summary>
/// Reads and writes browser policy under HKEY_LOCAL_MACHINE.
/// </summary>
/// <remarks>
/// Writes both the 64- and 32-bit registry views. The installed Chrome and Edge are
/// 64-bit, but a 32-bit reinstall reads the WOW6432Node view, and writing both costs
/// nothing while closing that gap. Reads come from the 64-bit view, which is the one
/// a current browser honours.
///
/// Under HKLM, so it applies to every user and a standard user cannot edit it. That
/// is friction, not a wall: an administrator, which is who this restrains, can still
/// change it. The reconciler answers that by rewriting every cycle, not by trusting
/// the ACL.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WindowsPolicyRegistry : IPolicyRegistry
{
    public IReadOnlyDictionary<string, PolicyValue> Read(ManagedBrowser browser)
    {
        ArgumentNullException.ThrowIfNull(browser);

        var values = new Dictionary<string, PolicyValue>(StringComparer.Ordinal);

        using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(browser.PolicyRoot, writable: false);
        if (key is null) return values;

        // List policies live in a subkey of numbered values. Any subkey made only of
        // numbered values is read as one; others, such as Recommended, are skipped.
        foreach (var subName in key.GetSubKeyNames())
        {
            using var sub = key.OpenSubKey(subName, writable: false);
            if (sub is null) continue;

            var names = sub.GetValueNames();
            if (names.Length == 0 || !names.All(n => int.TryParse(n, out _))) continue;

            values[subName] = PolicyValue.List(
                names.OrderBy(int.Parse).Select(n => sub.GetValue(n)?.ToString() ?? string.Empty));
        }

        foreach (var name in key.GetValueNames())
        {
            var kind = key.GetValueKind(name);
            var raw = key.GetValue(name);

            values[name] = kind switch
            {
                RegistryValueKind.DWord => PolicyValue.Dword(Convert.ToInt32(raw)),
                _ => PolicyValue.String(raw?.ToString() ?? string.Empty)
            };
        }

        return values;
    }

    public void Clear(ManagedBrowser browser, IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(browser);
        ArgumentNullException.ThrowIfNull(names);

        var wanted = names.ToArray();

        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var key = baseKey.OpenSubKey(browser.PolicyRoot, writable: true);
            if (key is null) continue;

            foreach (var name in wanted)
            {
                key.DeleteValue(name, throwOnMissingValue: false);
                key.DeleteSubKeyTree(name, throwOnMissingSubKey: false);
            }
        }
    }

    public void Write(ManagedBrowser browser, IReadOnlyDictionary<string, PolicyValue> values)
    {
        ArgumentNullException.ThrowIfNull(browser);
        ArgumentNullException.ThrowIfNull(values);

        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var key = baseKey.CreateSubKey(browser.PolicyRoot, writable: true);

            foreach (var (name, value) in values)
            {
                if (value.IsList)
                {
                    // Replaced whole, so an entry removed from the list does not
                    // linger as a stale numbered value past the new end.
                    key.DeleteSubKeyTree(name, throwOnMissingSubKey: false);

                    // An empty list is no key at all, which is how the browser reads it too.
                    if (value.Items.Count == 0) continue;

                    using var list = key.CreateSubKey(name, writable: true);

                    var index = 1;
                    foreach (var item in value.Items)
                    {
                        list.SetValue((index++).ToString(), item, RegistryValueKind.String);
                    }
                }
                else if (value.IsDword)
                {
                    key.SetValue(name, value.DwordData!.Value, RegistryValueKind.DWord);
                }
                else
                {
                    key.SetValue(name, value.StringData ?? string.Empty, RegistryValueKind.String);
                }
            }
        }
    }
}
