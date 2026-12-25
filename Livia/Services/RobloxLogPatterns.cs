using System.Text.RegularExpressions;

namespace Livia.Services;

/// <summary>
/// Provides predefined regular expressions for commonly used Roblox log patterns.
/// </summary>
public static class RobloxLogPatterns
{
    private static readonly IReadOnlyDictionary<RobloxLogPattern, Regex> Patterns =
        new Dictionary<RobloxLogPattern, Regex>
        {
            [RobloxLogPattern.JoiningGame] = new Regex(
                @"! Joining game '([0-9a-fA-F\-]{36})' place ([0-9]+) at ([0-9\.]+)",
                RegexOptions.Compiled | RegexOptions.CultureInvariant),

            [RobloxLogPattern.DisconnectReplicationData] = new Regex(
                @"\[FLog::Network\] Time to disconnect replication data: ([\d.]+)",
                RegexOptions.Compiled | RegexOptions.CultureInvariant)
        };

    /// <summary>
    /// Gets the regular expression associated with a predefined Roblox log pattern.
    /// </summary>
    /// <param name="pattern">The predefined pattern to retrieve.</param>
    /// <returns>The compiled regular expression.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The specified pattern is not defined.
    /// </exception>
    public static Regex Get(RobloxLogPattern pattern)
    {
        if (!Patterns.TryGetValue(pattern, out Regex? regex))
            throw new ArgumentOutOfRangeException(nameof(pattern), pattern, null);

        return regex;
    }
}
