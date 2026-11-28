using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using QuietLog.Core.Models;
using QuietLog.Core.Policies;
using QuietLog.Core.Services;
using QuietLog.Core.Utilities;
using Xunit;

namespace QuietLog.Tests;

public sealed class CoreFeatureTests
{
    [Theory]
    [InlineData("budget", "\"budget\"*")]
    [InlineData("Q3-review: \"urgent\"", "\"Q3\"* \"review\"* \"urgent\"*")]
    [InlineData("AND OR NOT ***", "\"AND\"* \"OR\"* \"NOT\"*")]
    [InlineData("   ---   ", null)]
    [InlineData(null, null)]
    public void FtsQuerySanitizer_PreventsSyntaxInjection(string? input, string? expected)
    {
        Assert.Equal(expected, FtsQuerySanitizer.BuildSafeMatchQuery(input));
    }

    [Theory]
    [InlineData("Meeting 2026-11-28 19:30", "Meeting 2026-11-28 19-30")]
    [InlineData("Client/Sync: Q4*Plan?", "Client-Sync- Q4-Plan")]
    [InlineData("   ", "QuietLog-Meeting")]
    public void FilenameSanitizer_ProducesValidWindowsFilenames(string input, string expected)
    {
        Assert.Equal(expected, FilenameSanitizer.Sanitize(input));
    }

    [Fact]
    public void FreeTierPolicy_Enforces20MinuteCapOnlyForFreeUsers()
    {
        Assert.False(FreeTierPolicy.ShouldStopRecording(isPro: false, TimeSpan.FromMinutes(19.5)));
        Assert.True(FreeTierPolicy.ShouldShowLimitWarning(isPro: false, TimeSpan.FromMinutes(19.5)));
        Assert.True(FreeTierPolicy.ShouldStopRecording(isPro: false, TimeSpan.FromMinutes(20)));
        Assert.False(FreeTierPolicy.ShouldStopRecording(isPro: true, TimeSpan.FromMinutes(90)));
        Assert.False(FreeTierPolicy.CanExportDocxOrSrt(isPro: false));
        Assert.True(FreeTierPolicy.CanExportDocxOrSrt(isPro: true));
    }

    [Fact]
    public void FreeTierPolicy_MergesChannelsChronologicallyAndDropsBlanks()
    {
        var pins = new[] { new TranscriptSegment(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15), "Pin", "Approved budget", "Decision") };
        var remote = new[] { new TranscriptSegment(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), "Remote", "Let's finalize Q4.") };
        var me = new[]
        {
            new TranscriptSegment(TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(14), "Me", "Agreed."),
            new TranscriptSegment(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(22), "Me", "   ")
        };

        var merged = FreeTierPolicy.MergeChronologically(pins, remote, me);
        Assert.Equal(3, merged.Count);
        Assert.Equal("Remote", merged[0].Speaker);
        Assert.Equal("Me", merged[1].Speaker);
        Assert.Equal("Pin", merged[2].Speaker);
    }

    [Fact]
    public void VaultDatabaseService_SavesAndSearchesWithHostileFtsCharacters()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"quietlog_test_{Guid.NewGuid():N}.db");
        try
        {
            var vault = new VaultDatabaseService(dbPath);
            var segments = new List<TranscriptSegment>
            {
                new(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(15), "Remote", "We approved the Q3-budget for Bengaluru."),
                new(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(22), "Pin", "Send contract Friday", "Action")
            };

            var id = vault.SaveMeeting("Client Sync", 180, segments);
            Assert.True(id > 0);

            var normalHits = vault.ListRecentMeetings("Bengaluru");
            Assert.Single(normalHits);

            var hostileHits = vault.ListRecentMeetings("Q3-budget: \"approved\"");
            Assert.Single(hostileHits);

            var loaded = vault.GetMeetingSegments(id);
            Assert.Equal(2, loaded.Count);
            Assert.Equal("Action", loaded[1].Tag);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath)) File.Delete(dbPath);
        }
    }

    [Fact]
    public void ExportService_GeneratesValidMarkdownSrtAndOpenXmlDocx()
    {
        var segments = new List<TranscriptSegment>
        {
            new(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(9), "Remote", "Ship v1.1 & verify <XML> escaping."),
            new(TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(12), "Pin", "Release Friday", "Decision")
        };

        var md = ExportService.BuildMarkdown("Release Review", segments);
        Assert.Contains("## Pinned Decisions & Actions", md);
        Assert.Contains("Preetam Shenoy", md);

        var srt = ExportService.BuildSrt(segments);
        Assert.Contains("00:00:05,000 --> 00:00:09,000", srt);

        var docxPath = Path.Combine(Path.GetTempPath(), $"quietlog_test_{Guid.NewGuid():N}.docx");
        try
        {
            ExportService.WriteDocx(docxPath, "Release Review & Sign-Off", segments);
            Assert.True(File.Exists(docxPath));

            using var zip = ZipFile.OpenRead(docxPath);
            Assert.NotNull(zip.GetEntry("[Content_Types].xml"));
            Assert.NotNull(zip.GetEntry("_rels/.rels"));
            var docEntry = zip.GetEntry("word/document.xml");
            Assert.NotNull(docEntry);

            using var reader = new StreamReader(docEntry!.Open());
            var docXml = XDocument.Parse(reader.ReadToEnd());
            Assert.Contains("Release Review &amp; Sign-Off", docXml.ToString());
            Assert.Contains("Release Review & Sign-Off", docXml.Root!.Value);
        }
        finally
        {
            if (File.Exists(docxPath)) File.Delete(docxPath);
        }
    }
}
