using System;
using System.IO;
using System.Linq;

namespace QuietLog.Core.Utilities;

public static class FilenameSanitizer
{
    private static readonly char[] ExtraInvalid = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    public static string Sanitize(string? name, string fallback = "QuietLog-Meeting")
    {
        if (string.IsNullOrWhiteSpace(name)) return fallback;
        var invalid = Path.GetInvalidFileNameChars().Concat(ExtraInvalid).ToHashSet();
        var cleaned = new string(name.Trim().Select(c => invalid.Contains(c) ? '-' : c).ToArray());
        while (cleaned.Contains("--", StringComparison.Ordinal))
            cleaned = cleaned.Replace("--", "-", StringComparison.Ordinal);
        cleaned = cleaned.Trim('-', '.', ' ');
        return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
    }
}
