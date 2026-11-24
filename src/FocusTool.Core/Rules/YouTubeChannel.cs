using System.Text.RegularExpressions;

namespace FocusTool.Core.Rules;

/// <summary>
/// One YouTube channel, as a rule names it: an <c>@handle</c> or a <c>UC...</c> channel id.
/// </summary>
/// <remarks>
/// Normalised so that the same channel always compares equal, whichever way it was
/// typed: "3Blue1Brown", "@3blue1brown" and "https://www.youtube.com/@3Blue1Brown/videos"
/// are one channel. Handles are case-insensitive on YouTube, so they are lowercased;
/// channel ids are case-sensitive, so they are kept as given. The extension reads the
/// channel off the page in the same two forms.
/// </remarks>
public static partial class YouTubeChannel
{
    /// <summary>The normalised channel, or null when the text names no channel.</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        var text = value.Trim();

        // A pasted address: keep the path, and read the channel from its first segments.
        var scheme = text.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) text = text[(scheme + 3)..];
        foreach (var host in (string[])["www.youtube.com/", "m.youtube.com/", "youtube.com/"])
        {
            if (text.StartsWith(host, StringComparison.OrdinalIgnoreCase))
            {
                text = text[host.Length..];
                break;
            }
        }

        var segments = text.Split(['/', '?', '#'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return null;

        if (segments[0].Equals("channel", StringComparison.OrdinalIgnoreCase))
        {
            return segments.Length > 1 && ChannelId().IsMatch(segments[1]) ? segments[1] : null;
        }

        var name = Uri.UnescapeDataString(segments[0]);
        if (ChannelId().IsMatch(name)) return name;

        name = name.TrimStart('@');
        return Handle().IsMatch(name) ? "@" + name.ToLowerInvariant() : null;
    }

    [GeneratedRegex("^UC[A-Za-z0-9_-]{22}$")]
    private static partial Regex ChannelId();

    // YouTube's handle rules: 3 to 30 letters, digits, underscores, hyphens and periods.
    [GeneratedRegex(@"^[\p{L}\p{N}_.-]{3,30}$")]
    private static partial Regex Handle();

    /// <summary>Whether a website pattern covers YouTube, so that naming channels means something.</summary>
    public static bool CoversYouTube(string pattern)
    {
        var host = pattern.Trim().ToLowerInvariant();
        var scheme = host.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) host = host[(scheme + 3)..];
        var slash = host.IndexOf('/');
        if (slash >= 0) host = host[..slash];
        host = host.TrimStart('*').TrimStart('.');

        return host == "youtube.com" || host.EndsWith(".youtube.com", StringComparison.Ordinal);
    }
}
