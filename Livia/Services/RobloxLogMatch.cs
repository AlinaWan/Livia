using System.Text.RegularExpressions;

namespace Livia.Services;

/// <summary>
/// Represents a matching line found in a Roblox log file.
/// </summary>
/// <param name="FilePath">The path of the log file containing the match.</param>
/// <param name="Timestamp">The UTC timestamp of the matching log line.</param>
/// <param name="Line">The complete matching log line.</param>
/// <param name="Match">The regular expression match.</param>
public sealed record RobloxLogMatch(
    string FilePath,
    DateTime Timestamp,
    string Line,
    Match Match);