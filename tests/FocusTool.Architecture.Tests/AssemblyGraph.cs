using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace FocusTool.Architecture.Tests;

/// <summary>
/// Reads assembly references straight out of compiled metadata.
/// </summary>
/// <remarks>
/// Metadata rather than reflection, because loading these assemblies into the
/// test process would pull their dependencies in transitively and blur exactly
/// the distinction being measured. The metadata reader sees what the compiler
/// actually recorded.
/// </remarks>
internal static class AssemblyGraph
{
    /// <summary>Walks up from the test binaries until the solution file appears.</summary>
    public static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            if (dir.EnumerateFiles("FocusTool.slnx").Any() || dir.EnumerateFiles("FocusTool.sln").Any())
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException(
            $"Could not locate the repository root above '{AppContext.BaseDirectory}'.");
    }

    /// <summary>
    /// Locates the compiled output of a project under src/, preferring the build
    /// configuration this test run was itself built in.
    /// </summary>
    public static string AssemblyPath(string projectName)
    {
        var configuration =
#if DEBUG
            "Debug";
#else
            "Release";
#endif

        var binRoot = Path.Combine(RepoRoot(), "src", projectName, "bin", configuration);

        if (!Directory.Exists(binRoot))
        {
            throw new InvalidOperationException(
                $"'{projectName}' has no {configuration} output at '{binRoot}'. Build the solution first.");
        }

        var candidate = Directory
            .EnumerateFiles(binRoot, projectName + ".dll", SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();

        return candidate
            ?? throw new InvalidOperationException($"No compiled '{projectName}.dll' found under '{binRoot}'.");
    }

    /// <summary>The simple names of every assembly this one references.</summary>
    public static IReadOnlySet<string> ReferencedAssemblies(string projectName)
    {
        using var stream = File.OpenRead(AssemblyPath(projectName));
        using var peReader = new PEReader(stream);

        var metadata = peReader.GetMetadataReader();

        return metadata.AssemblyReferences
            .Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Every project directory under src/ that produced a matching assembly.</summary>
    public static IEnumerable<string> AllProjectNames()
    {
        var srcRoot = Path.Combine(RepoRoot(), "src");

        return Directory
            .EnumerateDirectories(srcRoot)
            .Select(Path.GetFileName)
            .Where(name => name is not null && name.StartsWith("FocusTool.", StringComparison.Ordinal))
            .Select(name => name!)
            .Where(name => Directory.Exists(Path.Combine(srcRoot, name, "bin")));
    }
}
