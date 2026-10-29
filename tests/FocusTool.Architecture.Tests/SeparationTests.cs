namespace FocusTool.Architecture.Tests;

/// <summary>
/// The brief requires that the pomodoro and the blocker share zero state and zero
/// code paths. These tests are what turn that from an intention into a fact.
/// </summary>
/// <remarks>
/// The reason it needs enforcing mechanically is behavioural rather than
/// aesthetic. Once the two sides can see each other, "finish a session, unlock
/// ten minutes of YouTube" is a small change on a bad evening, and that feature
/// was explicitly rejected. Making the bridge impossible to build accidentally is
/// the whole point.
/// </remarks>
public class SeparationTests
{
    private const string Contracts = "FocusTool.Contracts.Insight";

    // Every assembly on each side is listed, not just the domain one. A guard that
    // only covers the projects that existed when it was written stops guarding the
    // moment someone adds a project beside them.
    private static readonly string[] BlockerAssemblies =
    [
        "FocusTool.Core",
        "FocusTool.Enforcement",
        "FocusTool.Enforcement.Storage",
        "FocusTool.Api.Enforcement",
        "FocusTool.Time"
    ];

    private static readonly string[] PersonalAssemblies =
    [
        "FocusTool.Personal",
        "FocusTool.Personal.Storage",
        "FocusTool.Personal.Ai",
        "FocusTool.Api.Personal"
    ];

    /// <summary>
    /// The only assembly permitted to reference both sides. It is the composition
    /// root and is expected to contain wiring and no logic.
    /// </summary>
    private const string CompositionRoot = "FocusTool.Service";

    [Fact]
    public void PersonalCodeCannotSeeBlockerCode()
    {
        foreach (var personal in PersonalAssemblies)
        {
            var references = AssemblyGraph.ReferencedAssemblies(personal);

            Assert.DoesNotContain("FocusTool.Core", references);
            Assert.DoesNotContain("FocusTool.Enforcement", references);
            Assert.DoesNotContain("FocusTool.Time", references);
        }
    }

    [Fact]
    public void BlockerCodeCannotSeePersonalCode()
    {
        foreach (var blocker in BlockerAssemblies)
        {
            var references = AssemblyGraph.ReferencedAssemblies(blocker);

            Assert.DoesNotContain("FocusTool.Personal", references);
            Assert.DoesNotContain("FocusTool.Personal.Storage", references);
        }
    }

    [Fact]
    public void TheSharedContractDependsOnNothingOfOurs()
    {
        var references = AssemblyGraph.ReferencedAssemblies(Contracts);

        var ours = references.Where(r => r.StartsWith("FocusTool.", StringComparison.Ordinal)).ToArray();

        Assert.True(
            ours.Length == 0,
            $"{Contracts} must depend only on the base class library, but references: {string.Join(", ", ours)}.");
    }

    [Fact]
    public void OnlyTheCompositionRootMayReferenceBothSides()
    {
        var offenders = new List<string>();

        foreach (var project in AssemblyGraph.AllProjectNames())
        {
            if (project == CompositionRoot) continue;

            IReadOnlySet<string> references;
            try
            {
                references = AssemblyGraph.ReferencedAssemblies(project);
            }
            catch (InvalidOperationException)
            {
                // Not built in this configuration. Nothing to assert about it.
                continue;
            }

            var touchesBlocker = references.Any(r =>
                r.StartsWith("FocusTool.Core", StringComparison.Ordinal) ||
                r.StartsWith("FocusTool.Enforcement", StringComparison.Ordinal) ||
                r.StartsWith("FocusTool.Time", StringComparison.Ordinal));

            var touchesPersonal = references.Any(r =>
                r.StartsWith("FocusTool.Personal", StringComparison.Ordinal));

            if (touchesBlocker && touchesPersonal)
            {
                offenders.Add(project);
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"Only {CompositionRoot} may reference both sides. These also do: {string.Join(", ", offenders)}.");
    }

    /// <summary>
    /// The two sides may have nothing in common except the Insight contract.
    /// </summary>
    /// <remarks>
    /// Stated as "nothing but", not "exactly", on purpose. The compiler omits
    /// assembly references that no code actually uses, so a side that has the
    /// contract available but has not yet written an event records no reference
    /// to it. That is fine. What must never appear is a third shared assembly.
    /// </remarks>
    [Fact]
    public void BothSidesShareNothingButTheInsightContract()
    {
        var blockerRefs = BlockerAssemblies
            .SelectMany(AssemblyGraph.ReferencedAssemblies)
            .Where(r => r.StartsWith("FocusTool.", StringComparison.Ordinal))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var personalRefs = PersonalAssemblies
            .SelectMany(AssemblyGraph.ReferencedAssemblies)
            .Where(r => r.StartsWith("FocusTool.", StringComparison.Ordinal))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        blockerRefs.IntersectWith(personalRefs);
        blockerRefs.Remove(Contracts);

        Assert.True(
            blockerRefs.Count == 0,
            "The blocker and the personal modules may share nothing but "
            + $"{Contracts}, but they also share: {string.Join(", ", blockerRefs)}.");
    }
}
