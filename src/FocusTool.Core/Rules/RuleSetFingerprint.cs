using System.Security.Cryptography;
using System.Text;

namespace FocusTool.Core.Rules;

/// <summary>
/// A stable identifier for what a rule set actually says.
/// </summary>
/// <remarks>
/// This is what decides whether a pending request has been <i>edited</i>, and an
/// edit restarts the seven-day wait from zero. So it has to answer one question
/// precisely: would this proposal restrict me differently from the last one?
///
/// Everything that does not affect that answer is excluded. Rules are sorted, so
/// reordering them is not an edit. Windows are sorted within a rule for the same
/// reason. Creation timestamps are excluded, because when a rule was written has
/// no bearing on what it permits.
///
/// Rule ids <b>are</b> included, because two rules sharing a target intersect and
/// dropping one of them changes what is permitted.
///
/// Getting this wrong in either direction is bad. Too sensitive, and opening an
/// edit form and closing it resets a countdown the user was six days into. Too
/// loose, and a proposal can be quietly swapped for a more appealing one while
/// the clock keeps running.
/// </remarks>
public static class RuleSetFingerprint
{
    public static string Compute(RuleSet rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var canonical = new StringBuilder();

        var ordered = rules.Rules
            .OrderBy(r => r.Kind)
            .ThenBy(r => r.Pattern, StringComparer.Ordinal)
            .ThenBy(r => r.Id, StringComparer.Ordinal);

        foreach (var rule in ordered)
        {
            canonical.Append(rule.Id).Append('')
                .Append(rule.Kind).Append('')
                .Append(rule.Pattern).Append('')
                .Append(rule.Tier).Append('')
                .Append(rule.SafeSearch ? '1' : '0').Append('')
                .Append(rule.BudgetMinutes?.ToString() ?? "-").Append('');

            // Only when on, so every fingerprint taken before taming existed is unchanged.
            if (rule.TameYouTube) canonical.Append("tame").Append('');

            // Likewise only when there are any. Already sorted by the rule.
            if (!rule.YouTubeChannels.IsEmpty)
            {
                canonical.Append("channels:").AppendJoin(',', rule.YouTubeChannels).Append('');
            }

            var windows = rule.Windows
                .OrderBy(w => w.Day)
                .ThenBy(w => w.Start)
                .ThenBy(w => w.End);

            foreach (var window in windows)
            {
                canonical.Append(window.Day).Append(':')
                    .Append(window.Start.ToString("HH\\:mm")).Append('-')
                    .Append(window.End.ToString("HH\\:mm")).Append(',');
            }

            canonical.Append('');
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()));

        return Convert.ToHexStringLower(hash);
    }
}
