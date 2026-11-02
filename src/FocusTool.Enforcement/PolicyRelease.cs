using FocusTool.Enforcement.Browser;

namespace FocusTool.Enforcement;

/// <summary>Takes this tool's browser policy back off.</summary>
public static class PolicyRelease
{
    /// <summary>
    /// Removes every value this tool writes and nothing else. With
    /// <paramref name="releaseExtension"/>, also takes the extension off the browser's
    /// force-install list, which makes the browser uninstall it.
    /// </summary>
    /// <remarks>
    /// Switching blocking off keeps the extension, as a folder-loaded one stays loaded,
    /// so switching back on does not wait for a store download. Uninstalling, or the
    /// end of a trial, releases it too. Other software's force-install entries are
    /// left as they were. Safe to call when nothing was ever written.
    /// </remarks>
    public static void Release(IPolicyRegistry registry, ManagedBrowser browser, bool releaseExtension) =>
        Release(registry, browser, releaseExtension ? ExtensionIdentity.StoreIds : []);

    /// <summary>As above, taking the force-install entries for <paramref name="extensionIds"/> off.</summary>
    public static void Release(IPolicyRegistry registry, ManagedBrowser browser, IReadOnlyCollection<string> extensionIds)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(browser);
        ArgumentNullException.ThrowIfNull(extensionIds);

        registry.Clear(browser, BrowserPolicy.ManagedValueNames);

        if (extensionIds.Count == 0) return;

        if (!registry.Read(browser).TryGetValue(BrowserPolicy.ExtensionInstallForcelistValue, out var list)
            || !list.IsList)
        {
            return;
        }

        var rest = BrowserPolicy.WithoutEntriesFor(list.Items, extensionIds).ToArray();
        if (rest.Length == list.Items.Count) return;

        // Written rather than cleared, so the entries that are not this tool's stay.
        registry.Write(browser, new Dictionary<string, PolicyValue>(StringComparer.Ordinal)
        {
            [BrowserPolicy.ExtensionInstallForcelistValue] = PolicyValue.List(rest)
        });
    }
}
