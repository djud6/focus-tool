namespace FocusTool.Enforcement;

/// <summary>Whether a break has the rules lifted right now.</summary>
/// <remarks>
/// Asked once per enforcement cycle, so a break starts and ends within one cycle.
/// Asking also moves breaks along: a wait that has run out starts its break, and a
/// break that has run out ends, whether or not anyone has the app open.
/// </remarks>
public interface IBreakGate
{
    Task<bool> IsBreakActiveAsync(CancellationToken cancellationToken = default);
}
