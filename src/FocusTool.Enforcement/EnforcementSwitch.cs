namespace FocusTool.Enforcement;

/// <summary>Whether this service has been told to enforce at all.</summary>
/// <remarks>
/// Lives here rather than beside the Windows options so the API can report it
/// without referencing platform code. The status endpoint used to hard-code
/// true, which put "Enforcing" in the UI on a development machine where the loop
/// had logged that it was blocking nothing. A status line that claims protection
/// that is not there is worse than no status line.
/// </remarks>
public sealed record EnforcementSwitch(bool Enabled);
