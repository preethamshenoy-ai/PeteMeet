using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace QuietLog.Core.Utilities;

/// <summary>
/// Converts raw user input into a safe SQLite FTS5 prefix query so hyphens, quotes, colons,
/// or boolean keywords never throw a syntax exception while preserving Unicode combining marks.
/// </summary>
public static partial class FtsQuerySanitizer
{
    private const int MaximumQueryLength = 512;
    private const int MaximumSearchTerms = 12;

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

    internal static string NormalizeLibraryText(string text)
        => string.Join(" ", ReadLibraryTerms(text).Select(FormatLibraryTerm));

    internal static string[] GetLibraryQueryTerms(string rawInput)
        => ReadLibraryTerms(rawInput[..Math.Min(rawInput.Length, MaximumQueryLength)])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaximumSearchTerms)
            .ToArray();

    internal static string BuildLibraryMatchQuery(IEnumerable<string> terms, string separator)
        => string.Join(separator, terms.Select(term =>
        {
            var formatted = FormatLibraryTerm(term);
            return formatted.Contains(' ') || IsJapanese(term.EnumerateRunes().First())
                ? $"\"{formatted}\""
                : $"\"{formatted}\"*";
        }));

    private static IEnumerable<string> ReadLibraryTerms(string text)
    {
        var term = new StringBuilder();
        bool japaneseTerm = false;
        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            bool isMark = category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
            bool isWord = Rune.IsLetterOrDigit(rune) || category is UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber;
            bool japanese = IsJapanese(rune);
            if (term.Length > 0 && !isMark && (!isWord || japanese != japaneseTerm))
            {
                yield return term.ToString().Normalize(NormalizationForm.FormKC);
                term.Clear();
            }

            if (isWord || (isMark && term.Length > 0))
            {
                if (term.Length == 0)
                    japaneseTerm = japanese;
                term.Append(rune.ToString());
            }
        }

        if (term.Length > 0)
            yield return term.ToString().Normalize(NormalizationForm.FormKC);
    }

    // SQLite's default token boundaries treat contiguous Japanese text as a single word.
    // Index its text elements separately so a MATCH phrase can start within a Japanese sentence.
    private static string FormatLibraryTerm(string term)
    {
        if (!IsJapanese(term.EnumerateRunes().First()))
            return term;

        var result = new StringBuilder();
        var textElements = StringInfo.GetTextElementEnumerator(term);
        while (textElements.MoveNext())
        {
            if (result.Length != 0)
                result.Append(' ');
            result.Append(textElements.GetTextElement());
        }
        return result.ToString();
    }

    private static bool IsJapanese(Rune rune)
        => rune.Value is >= 0x3040 and <= 0x30FF or >= 0x31F0 and <= 0x31FF
            or >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF
            or >= 0xF900 and <= 0xFAFF or >= 0xFF66 and <= 0xFF9F
            or >= 0x20000 and <= 0x323AF;
}
