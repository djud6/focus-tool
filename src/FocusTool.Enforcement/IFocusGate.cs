using FocusTool.Core.Rules;

namespace FocusTool.Enforcement;

/// <summary>What a running focus session adds to the rules.</summary>
/// <remarks>
/// A focus session only ever adds Blocked rules, so applying it is a tightening and
/// needs no wait. Every place that computes what is blocked applies it after a break
/// has lifted the rules, so a break does not lift a focus session.
/// </remarks>
public interface IFocusGate
{
    /// <summary>The rules with the focus list added as Blocked, while a session is on.</summary>
    RuleSet Apply(RuleSet rules, DateTimeOffset nowUtc);

    /// <summary>When the running focus block ends, or null when none is running.</summary>
    DateTimeOffset? ActiveUntilUtc(DateTimeOffset nowUtc);

    /// <summary>Completes the next time a focus block starts, so the loop acts at once.</summary>
    Task Changed { get; }
}
