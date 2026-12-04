using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using QuietLog.Core.Models;
using QuietLog.Core.Resources;
using QuietLog.Core.Services;
using QuietLog.Core.Utilities;
using Xunit;

namespace QuietLog.Tests;

public sealed partial class LocalizationAndI18nTests
{
    private static readonly string[] SupportedCultures = ["en-US", "hi-IN", "es-ES", "fr-FR", "de-DE", "ja-JP"];
    private static readonly string[] NonEnglishResourceTags = ["hi", "es", "fr", "de", "ja"];

    [GeneratedRegex(@"\{(\d+)\}")]
    private static partial Regex FormatPlaceholderRegex();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "QuietLog.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate QuietLog.sln from test base directory.");
    }

    private static Dictionary<string, string> LoadXmlResourceEntries(string path)
    {
        var doc = XDocument.Load(path);
        return doc.Root!
            .Elements("data")
            .ToDictionary(
                e => e.Attribute("name")!.Value,
                e => e.Element("value")?.Value ?? string.Empty,
                StringComparer.Ordinal);
    }

    private static string[] ExtractPlaceholders(string value)
        => FormatPlaceholderRegex()
            .Matches(value)
            .Select(m => m.Value)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(v => v, StringComparer.Ordinal)
            .ToArray();

    [Fact]
    public void CoreResx_AllCultures_HaveCompleteKeysAndMatchingFormatPlaceholders()
    {
        var root = FindRepoRoot();
        var basePath = Path.Combine(root, "QuietLog.Core", "Resources", "AppStrings.resx");
        var baseEntries = LoadXmlResourceEntries(basePath);
        Assert.NotEmpty(baseEntries);

        foreach (var tag in NonEnglishResourceTags)
        {
            var locPath = Path.Combine(root, "QuietLog.Core", "Resources", $"AppStrings.{tag}.resx");
            Assert.True(File.Exists(locPath), $"Missing .resx file: {locPath}");
            var locEntries = LoadXmlResourceEntries(locPath);

            Assert.Equal(baseEntries.Keys.OrderBy(k => k), locEntries.Keys.OrderBy(k => k));

            foreach (var (key, baseVal) in baseEntries)
            {
                Assert.True(locEntries.TryGetValue(key, out var locVal));
                Assert.False(string.IsNullOrWhiteSpace(locVal), $"Empty value for '{key}' in {tag}");
                Assert.Equal(ExtractPlaceholders(baseVal), ExtractPlaceholders(locVal!));
            }
        }
    }

    [Fact]
    public void AppStrings_ResolvesSpecificAndRegionalCultures_AndFallsBackToEnglish()
    {
        var englishTitle = AppStrings.Get(nameof(AppStrings.MarkdownTranscriptHeading), CultureInfo.GetCultureInfo("en-US"));
        Assert.Equal("Full Transcript", englishTitle);

        // Specific & regional cultures should resolve their neutral satellite assemblies
        foreach (var locale in new[] { "hi-IN", "es-ES", "es-MX", "fr-FR", "fr-CA", "de-DE", "de-AT", "ja-JP" })
        {
            var localized = AppStrings.Get(nameof(AppStrings.MarkdownTranscriptHeading), CultureInfo.GetCultureInfo(locale));
            Assert.False(string.IsNullOrWhiteSpace(localized));
            Assert.NotEqual(englishTitle, localized);
        }

        // Unsupported cultures fall back cleanly to default English resources
        var fallback = AppStrings.Get(nameof(AppStrings.MarkdownTranscriptHeading), CultureInfo.GetCultureInfo("pt-BR"));
        Assert.Equal(englishTitle, fallback);
    }

    [Fact]
    public void WinUiResw_AllLocales_HaveIdenticalKeysAndCoverEveryMainWindowXUid()
    {
        var root = FindRepoRoot();
        var xamlPath = Path.Combine(root, "QuietLog", "MainWindow.xaml");
        var xamlDoc = XDocument.Load(xamlPath);
        XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";

        var xuids = xamlDoc.Descendants()
            .Select(e => e.Attribute(xNs + "Uid")?.Value)
            .Where(v => !string.IsNullOrEmpty(v))
            .Cast<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(xuids);

        var enResw = LoadXmlResourceEntries(Path.Combine(root, "QuietLog", "Strings", "en-US", "Resources.resw"));
        Assert.NotEmpty(enResw);

        foreach (var uid in xuids)
        {
            Assert.Contains(enResw.Keys, k => k.StartsWith(uid + ".", StringComparison.Ordinal));
        }

        foreach (var tag in NonEnglishResourceTags)
        {
            var reswPath = Path.Combine(root, "QuietLog", "Strings", tag, "Resources.resw");
            Assert.True(File.Exists(reswPath), $"Missing WinUI .resw file: {reswPath}");
            var entries = LoadXmlResourceEntries(reswPath);

            Assert.Equal(enResw.Keys.OrderBy(k => k), entries.Keys.OrderBy(k => k));
            foreach (var (key, val) in entries)
            {
                Assert.False(string.IsNullOrWhiteSpace(val), $"Empty .resw value for '{key}' in {tag}");
            }
        }
    }

    [Theory]
    [InlineData("बैठक निर्णय: \"बजट\"", "\"बैठक\"* \"निर्णय\"* \"बजट\"*")]
    [InlineData("Cafe\u0301 re\u0301sume\u0301", "\"Cafe\u0301\"* \"re\u0301sume\u0301\"*")]
    [InlineData("Straße, Noël & mañana!", "\"Straße\"* \"Noël\"* \"mañana\"*")]
    [InlineData("議事録 確認", "\"議事録\"* \"確認\"*")]
    [InlineData("مناقشة الميزانية", "\"مناقشة\"* \"الميزانية\"*")]
    public void FtsQuerySanitizer_PreservesMultilingualScriptsAndCombiningMarks(string input, string expected)
    {
        Assert.Equal(expected, FtsQuerySanitizer.BuildSafeMatchQuery(input));
    }

    [Fact]
    public void VaultDatabaseService_SupportsMultilingualFtsAndCultureDateFormatting()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"quietlog_i18n_{Guid.NewGuid():N}.db");
        try
        {
            var vault = new VaultDatabaseService(dbPath);
            vault.SaveMeeting("Q4 बैठक", 120,
            [
                new TranscriptSegment(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8), "Remote", "हमने अंतिम निर्णय लिया।")
            ]);
            vault.SaveMeeting("定例会議", 90,
            [
                new TranscriptSegment(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), "Remote", "議事録を確認しました。")
            ]);
            vault.SaveMeeting("Straße & Café", 60,
            [
                new TranscriptSegment(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(6), "Me", "Große Straße à bientôt mañana")
            ]);

            Assert.Single(vault.ListRecentMeetings("निर्णय"));
            Assert.Single(vault.ListRecentMeetings("議事録を確認しました"));
            Assert.Single(vault.ListRecentMeetings("Große: \"bientôt\""));

            // Verify localized date formatting varies cleanly by culture
            var deList = vault.ListRecentMeetings(displayCulture: CultureInfo.GetCultureInfo("de-DE"));
            var jaList = vault.ListRecentMeetings(displayCulture: CultureInfo.GetCultureInfo("ja-JP"));
            Assert.Equal(3, deList.Count);
            Assert.Equal(3, jaList.Count);
            Assert.Contains(".", deList[0].CreatedLocal); // dd.MM.yyyy
            Assert.Contains("/", jaList[0].CreatedLocal); // yyyy/MM/dd
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath)) File.Delete(dbPath);
        }
    }

    [Theory]
    [MemberData(nameof(CultureData))]
    public void ExportService_LocalizesMarkdownAndDocx_AndKeepsSrtTimecodesInvariant(string locale)
    {
        var culture = CultureInfo.GetCultureInfo(locale);
        var segments = new List<TranscriptSegment>
        {
            new(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(9.25), "Remote", "निर्णय / 議事録 / Straße & <XML>"),
            new(TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(12), "Pin", "Aprobado · Décision", "Action")
        };

        var md = ExportService.BuildMarkdown("", segments, new DateTime(2026, 11, 28, 14, 30, 0), culture);
        Assert.Contains(AppStrings.Get(nameof(AppStrings.UntitledMeeting), culture), md);
        Assert.Contains(AppStrings.Get(nameof(AppStrings.MarkdownPinsHeading), culture), md);
        Assert.Contains(AppStrings.Get(nameof(AppStrings.MarkdownTranscriptHeading), culture), md);

        var prompt = ExportService.BuildLlmSummaryPrompt("Sync", segments, culture);
        Assert.StartsWith(AppStrings.Get(nameof(AppStrings.LlmSummaryPromptInstruction), culture), prompt);

        // SRT timestamps must always use comma milliseconds and ASCII colons even in comma/period locales
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            var srt = ExportService.BuildSrt(segments);
            Assert.Contains("00:00:05,000 --> 00:00:09,250", srt);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }

        var docxPath = Path.Combine(Path.GetTempPath(), $"quietlog_i18n_{locale}_{Guid.NewGuid():N}.docx");
        try
        {
            ExportService.WriteDocx(docxPath, "निर्णय & 議事録", segments, new DateTime(2026, 11, 28, 14, 30, 0), culture);
            using var zip = ZipFile.OpenRead(docxPath);
            using var reader = new StreamReader(zip.GetEntry("word/document.xml")!.Open());
            var xml = XDocument.Parse(reader.ReadToEnd());
            Assert.Contains("निर्णय & 議事録", xml.Root!.Value);
            Assert.Contains("Straße & <XML>", xml.Root!.Value);
        }
        finally
        {
            if (File.Exists(docxPath)) File.Delete(docxPath);
        }
    }

    [Theory]
    [InlineData("निर्णय: Q4/बैठक?", "निर्णय- Q4-बैठक")]
    [InlineData("定例会議:2026/11", "定例会議-2026-11")]
    [InlineData("Réunion: Équipe*Q4?", "Réunion- Équipe-Q4")]
    public void FilenameSanitizer_PreservesUnicodeScripts(string input, string expected)
    {
        Assert.Equal(expected, FilenameSanitizer.Sanitize(input));
    }

    public static IEnumerable<object[]> CultureData()
        => SupportedCultures.Select(c => new object[] { c });
}
