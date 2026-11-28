using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace QuietLog.Core.Utilities;

/// <summary>
/// Converts raw user input into a safe SQLite FTS5 prefix query so hyphens, quotes, colons,
/// or boolean keywords never throw a syntax exception while preserving Unicode combining marks.
/// </summary>
public static partial class FtsQuerySanitizer
{
    [GeneratedRegex(@"[\p{L}\p{M}\p{N}_]+")]
    private static partial Regex TokenRegex();

    public static string? BuildSafeMatchQuery(string? rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput)) return null;

        var tokens = new List<string>();
        foreach (Match match in TokenRegex().Matches(rawInput))
        {
            var token = match.Value;
            if (!string.IsNullOrEmpty(token))
            {
                tokens.Add($"\"{token}\"*");
            }
        }

        return tokens.Count == 0 ? null : string.Join(" ", tokens);
    }
}
