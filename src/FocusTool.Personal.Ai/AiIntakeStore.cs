using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace FocusTool.Personal.Ai;

/// <summary>What the AI reader needs to make a call. Only built to make one; never returned.</summary>
public sealed record AiIntakeConfig(string Provider, string Model, string ApiKey);

/// <summary>
/// The AI reader's provider, model and key, in one small JSON file whose key field is
/// encrypted with DPAPI.
/// </summary>
/// <remarks>
/// For a personal build the key lives on this machine, beside the API token in
/// ProgramData (docs/step2-ai-intake.md). The key is encrypted with the machine's DPAPI
/// key rather than the user's, because the service runs as LocalSystem and has to read
/// what the desktop app, through the service, wrote. Machine scope means any account on
/// this PC could decrypt it, so the file itself is also closed to everyone but SYSTEM,
/// Administrators and the account that wrote it. A key copied off the disk or out of a
/// backup is useless elsewhere, and ordinary accounts on a shared PC cannot read it.
///
/// Provider and model stay readable, so the settings screen can say what is in use
/// without decrypting anything. The key is never logged and never returned: it goes in
/// through <see cref="Configure"/> and only comes out to build a request.
/// </remarks>
public sealed class AiIntakeStore : IAiIntakeSettings
{
    public const string FileName = "ai-intake.json";

    // Ties the ciphertext to this purpose, so another DPAPI blob on the machine cannot
    // be swapped in and read as a key.
    private static readonly byte[] Entropy = "FocusTool.ai-intake-key.v1"u8.ToArray();

    private readonly string _path;

    /// <param name="path">The settings file. Tests pass a temporary path; the service passes ProgramData's.</param>
    public AiIntakeStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
    }

    public AiIntakeState State =>
        Read() is { } config ? new AiIntakeState(true, config.Provider, config.Model) : AiIntakeState.Off;

    /// <summary>The whole configuration, or null when there is none or the key cannot be decrypted here.</summary>
    /// <remarks>
    /// A file that will not read (copied from another machine, damaged, or hand-edited)
    /// reads as no configuration rather than an error, so intake falls back to the line
    /// reader and the settings screen offers to set a key again.
    /// </remarks>
    public AiIntakeConfig? Read()
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(_path)) return null;

        try
        {
            var stored = JsonSerializer.Deserialize<StoredConfig>(File.ReadAllBytes(_path));
            if (stored is null || !AiProviders.IsKnown(stored.Provider) || string.IsNullOrEmpty(stored.ProtectedKey))
            {
                return null;
            }

            var plain = ProtectedData.Unprotect(
                Convert.FromBase64String(stored.ProtectedKey), Entropy, DataProtectionScope.LocalMachine);
            var key = Encoding.UTF8.GetString(plain);
            CryptographicOperations.ZeroMemory(plain);

            if (key.Length == 0) return null;

            var model = string.IsNullOrWhiteSpace(stored.Model) ? AiProviders.DefaultModel(stored.Provider) : stored.Model;
            return new AiIntakeConfig(stored.Provider, model, key);
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException
                                       or JsonException or FormatException)
        {
            return null;
        }
    }

    public void Configure(string provider, string apiKey, string? model)
    {
        if (!AiProviders.IsKnown(provider)) throw new ArgumentOutOfRangeException(nameof(provider), provider, "Unknown AI provider.");
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("The key is protected with DPAPI, which needs Windows.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);

        var plain = Encoding.UTF8.GetBytes(apiKey);
        var cipher = ProtectedData.Protect(plain, Entropy, DataProtectionScope.LocalMachine);
        CryptographicOperations.ZeroMemory(plain);

        var stored = new StoredConfig(
            provider,
            string.IsNullOrWhiteSpace(model) ? AiProviders.DefaultModel(provider) : model.Trim(),
            Convert.ToBase64String(cipher));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(stored, new JsonSerializerOptions { WriteIndented = true });

        // Written beside the target and moved over it, so a crash mid-write leaves the
        // old settings or the new ones, never half of them. The file is created with its
        // ACL, so there is no moment when it is readable by everyone.
        var temporary = _path + ".tmp";
        using (var stream = new FileInfo(temporary).Create(
                   FileMode.Create, FileSystemRights.Write, FileShare.None, 4096, FileOptions.None, RestrictedAccess()))
        {
            stream.Write(bytes);
        }

        File.Move(temporary, _path, overwrite: true);
    }

    public void Clear()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }

    /// <summary>SYSTEM, Administrators and whoever is writing it; nothing inherited.</summary>
    /// <remarks>
    /// The writer is the service account when installed, and the developer when the
    /// service is run by hand, who then keeps access to their own settings.
    /// </remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static FileSecurity RestrictedAccess()
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        var principals = new List<SecurityIdentifier>
        {
            new(WellKnownSidType.LocalSystemSid, null),
            new(WellKnownSidType.BuiltinAdministratorsSid, null)
        };
        if (WindowsIdentity.GetCurrent().User is { } owner && !principals.Contains(owner)) principals.Add(owner);

        foreach (var principal in principals)
        {
            security.AddAccessRule(new FileSystemAccessRule(principal, FileSystemRights.FullControl, AccessControlType.Allow));
        }

        return security;
    }

    private sealed record StoredConfig(string Provider, string? Model, string ProtectedKey);
}
