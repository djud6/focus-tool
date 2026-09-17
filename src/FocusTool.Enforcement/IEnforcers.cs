using FocusTool.Enforcement.Browser;

namespace FocusTool.Enforcement;

/// <summary>Writes and verifies browser policy in the registry.</summary>
/// <remarks>
/// The real implementation writes under HKEY_LOCAL_MACHINE in both the 64- and
/// 32-bit views, so a browser reinstalled in the other bitness still reads the
/// policy. Behind this interface so the reconciler can be tested without a registry.
/// </remarks>
public interface IPolicyRegistry
{
    /// <summary>Current values under a browser's policy root, by name.</summary>
    IReadOnlyDictionary<string, PolicyValue> Read(ManagedBrowser browser);

    /// <summary>Writes the given values, replacing what is there.</summary>
    void Write(ManagedBrowser browser, IReadOnlyDictionary<string, PolicyValue> values);

    /// <summary>
    /// Removes the named values, and any list subkeys with those names.
    /// </summary>
    /// <remarks>
    /// What makes a trial on a real machine safe: stopping the tool puts the browser
    /// back exactly as it was, without needing to know what it looked like before,
    /// because the tool only ever adds values of its own.
    /// </remarks>
    void Clear(ManagedBrowser browser, IEnumerable<string> names);
}

public sealed record RunningProcess(int Pid, string Name, string? ExecutablePath);

/// <summary>Observes and terminates processes.</summary>
public interface IProcessController
{
    IReadOnlyList<RunningProcess> List();

    /// <summary>Terminates a process. Returns false if it was already gone or could not be killed.</summary>
    bool Terminate(int pid);
}

/// <summary>Decides whether a running browser is one the tool manages.</summary>
/// <remarks>
/// Not a simple name match. A managed browser is the real Chrome or Edge, correctly
/// signed, running from its registered install path. Anything else that is a browser,
/// a portable copy, a rename, Firefox, Brave, is unmanaged and gets terminated,
/// because the policy only reaches browsers installed in the normal place.
/// </remarks>
public interface IBrowserClassifier
{
    BrowserClass Classify(RunningProcess process);
}

public enum BrowserClass
{
    /// <summary>Not a browser. Leave it alone.</summary>
    NotABrowser = 0,

    /// <summary>A managed browser in its expected location. Leave it alone.</summary>
    Managed = 1,

    /// <summary>A browser the policy does not reach. Terminate it.</summary>
    Unmanaged = 2
}
