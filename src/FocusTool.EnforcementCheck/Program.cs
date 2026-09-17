using FocusTool.Enforcement.Browser;
using FocusTool.Enforcement.Windows;

// Read-only diagnostic for the Windows enforcement adapters. It never writes the
// registry and never terminates anything. It reports what the adapters see, so the
// classifier and readers can be judged on the host; writes and kills are the VM's job.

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
Console.WriteLine("== Focus Tool extension in Edge profiles (read only) ==");
Console.WriteLine($"  Extension id: {ExtensionIdentity.UnpackedId}");
Console.WriteLine($"  Probe: {new EdgeProfileExtensionProbe().Probe()}");
