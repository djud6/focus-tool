using FocusTool.Enforcement.Browser;
using FocusTool.Enforcement.Windows;

// Diagnostic for the Windows enforcement adapters. With no arguments it is read only:
// it reports what the adapters see, and never terminates anything.
//
// With --revert it removes every browser policy value this tool writes, and nothing
// else. That is the rescue path for a trial on a real machine, and it uses the same
// list the tool writes from, so the two cannot drift apart.

if (args.Contains("--revert", StringComparer.OrdinalIgnoreCase))
{
    var policy = new WindowsPolicyRegistry();
    foreach (var browser in ManagedBrowser.All)
    {
        FocusTool.Enforcement.PolicyRelease.Release(policy, browser, releaseExtension: true);
        Console.WriteLine($"Removed Focus Tool's policy values from {browser.Name}.");
    }

    Console.WriteLine("The browser is back to its own settings. Restart it to be sure.");
    return;
}


var processes = new WindowsProcessController();
var classifier = new WindowsBrowserClassifier();
var registry = new WindowsPolicyRegistry();

Console.WriteLine("== Browser-class processes, as the classifier sees them ==");
var running = processes.List();
var interesting = running.Where(p =>
    p.Name.Contains("chrome", StringComparison.OrdinalIgnoreCase) ||
    p.Name.Contains("edge", StringComparison.OrdinalIgnoreCase) ||
    p.Name.Contains("firefox", StringComparison.OrdinalIgnoreCase) ||
    p.Name.Contains("brave", StringComparison.OrdinalIgnoreCase)).ToList();

if (interesting.Count == 0)
{
    Console.WriteLine("  (no browsers running; open Chrome or Edge and re-run to verify Managed)");
}

foreach (var p in interesting)
{
    Console.WriteLine($"  {classifier.Classify(p),-12} {p.Name,-14} {p.ExecutablePath}");
}

Console.WriteLine();
Console.WriteLine("== Current browser policy in the registry (read only) ==");
foreach (var b in ManagedBrowser.All)
{
    var values = registry.Read(b);
    Console.WriteLine($"  {b.Name}: {(values.Count == 0 ? "no policy set" : values.Count + " value(s)")}");
    foreach (var (name, _) in values) Console.WriteLine($"      {name}");
}

Console.WriteLine();
Console.WriteLine($"Total processes enumerated: {running.Count}");

Console.WriteLine();
Console.WriteLine("== Focus Tool extension in browser profiles (read only) ==");
Console.WriteLine($"  Extension id: {ExtensionIdentity.UnpackedId}");
var probe = new ChromiumProfileExtensionProbe();
foreach (var b in ManagedBrowser.All)
{
    Console.WriteLine($"  {b.Name}: {probe.Probe(b)}");
}
