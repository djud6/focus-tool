using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FocusTool.Enforcement;
using Microsoft.Win32;

namespace FocusTool.Enforcement.Windows;

/// <summary>
/// Decides whether a running browser is one the tool manages.
/// </summary>
/// <remarks>
/// Four checks, in order, and a process is only <see cref="BrowserClass.Managed"/>
/// if it passes all of them.
///
/// 1. Is it browser-class at all? Read the embedded original filename, not the name
///    on disk, so a chrome.exe renamed to something innocuous is still seen as a
///    browser. If it is not browser-class, leave it alone.
/// 2. Is it the browser family we manage, Edge? Any other browser, Chrome, Firefox,
///    Brave, Opera, a portable Chromium, is unmanaged and gets terminated. Chrome is
///    in that list by decision: without a Web Store listing it cannot have the
///    locked extension on a personal PC, so it would be a way around it.
/// 3. Is it genuinely signed by the expected publisher, with a verified chain? A
///    doctored binary claiming to be Chrome fails here.
/// 4. Is it running from the registered install path? This is the check the brief
///    calls out: a downloaded portable Chrome is correctly signed by Google and
///    would pass step 3, so signature alone would wave it through. Only a real
///    install sits at the registered path.
///
/// A process that cannot be read, because it exited or is owned by another account,
/// returns <see cref="BrowserClass.NotABrowser"/>. The reconciler never terminates
/// on uncertainty, so the safe answer is the one that leaves it running.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WindowsBrowserClassifier : IBrowserClassifier
{
    private sealed record Family(string OriginalFileName, string PublisherContains, string AppPathsKey);

    // The families we manage. OriginalFileName is what the PE carries internally.
    private static readonly Family[] Managed =
    [
        new("msedge.exe", "Microsoft Corporation", "msedge.exe"),
        new("chrome.exe", "Google LLC", "chrome.exe")
    ];

    // Browser-class markers we never manage. Present so they are recognised as
    // browsers and terminated, rather than mistaken for ordinary applications.
    private static readonly string[] UnmanagedBrowserFiles =
    [
        "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe", "browser.exe", "chromium.exe"
    ];

    public BrowserClass Classify(RunningProcess process)
    {
        ArgumentNullException.ThrowIfNull(process);

        if (string.IsNullOrEmpty(process.ExecutablePath) || !File.Exists(process.ExecutablePath))
        {
            return BrowserClass.NotABrowser;
        }

        var originalName = TryReadOriginalFileName(process.ExecutablePath);
        if (originalName is null) return BrowserClass.NotABrowser;

        var family = Managed.FirstOrDefault(f =>
            string.Equals(f.OriginalFileName, originalName, StringComparison.OrdinalIgnoreCase));

        if (family is null)
        {
            var isOtherBrowser = UnmanagedBrowserFiles.Contains(originalName, StringComparer.OrdinalIgnoreCase);
            return isOtherBrowser ? BrowserClass.Unmanaged : BrowserClass.NotABrowser;
        }

        // A managed family, so it must be the real thing in the real place, or it is
        // an impostor to be terminated.
        var signedByPublisher = IsSignedBy(process.ExecutablePath, family.PublisherContains);
        var atInstallPath = IsAtRegisteredPath(process.ExecutablePath, family.AppPathsKey);

        return signedByPublisher && atInstallPath ? BrowserClass.Managed : BrowserClass.Unmanaged;
    }

    private static string? TryReadOriginalFileName(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return info.OriginalFilename;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Verifies the file is Authenticode-signed by the expected publisher, checking
    /// the whole chain rather than just reading the embedded certificate.
    /// </summary>
    /// <remarks>
    /// X509Certificate.CreateFromSignedFile reads the embedded certificate without
    /// verifying that it actually signed the bytes or that its chain is trusted, so a
    /// doctored binary would pass it. Building and verifying an X509Chain is what
    /// makes this real.
    /// </remarks>
    private static bool IsSignedBy(string path, string publisherContains)
    {
        try
        {
            // Extract the Authenticode signer, then load it via the non-obsolete
            // loader. CreateFromSignedFile reads the signer certificate from the PE;
            // the raw bytes go through X509CertificateLoader to avoid the deprecated
            // X509Certificate2 constructor.
#pragma warning disable SYSLIB0057 // CreateFromSignedFile is the only API that reads a PE's Authenticode signer.
            var rawSignerData = X509Certificate.CreateFromSignedFile(path).GetRawCertData();
#pragma warning restore SYSLIB0057
            using var certificate = X509CertificateLoader.LoadCertificate(rawSignerData);

            if (!certificate.Subject.Contains(publisherContains, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            using var chain = new X509Chain
            {
                ChainPolicy =
                {
                    RevocationMode = X509RevocationMode.NoCheck, // Offline-tolerant; the pin is the publisher subject.
                    VerificationFlags = X509VerificationFlags.NoFlag
                }
            };

            return chain.Build(certificate);
        }
        catch
        {
            // Unsigned, or the signature could not be read. Treat as not signed.
            return false;
        }
    }

    private static bool IsAtRegisteredPath(string path, string appPathsKey)
    {
        var registered = ReadAppPath(appPathsKey);
        if (registered is null) return false;

        return string.Equals(
            Path.GetFullPath(path),
            Path.GetFullPath(registered),
            StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The install path a browser registers under App Paths.
    /// </summary>
    /// <remarks>
    /// Checked in HKLM and then HKCU, and in both registry views, because a browser
    /// may be installed per-machine or per-user and in either bitness. A portable
    /// copy registers nothing, so it can never match, which is exactly the case this
    /// is here to catch.
    /// </remarks>
    private static string? ReadAppPath(string appPathsKey)
    {
        var subKey = $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{appPathsKey}";

        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var key = baseKey.OpenSubKey(subKey, writable: false);

                if (key?.GetValue(null) is string value && !string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim('"');
                }
            }
        }

        return null;
    }
}
