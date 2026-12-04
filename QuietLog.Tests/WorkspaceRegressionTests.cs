using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using NAudio.Wave;
using QuietLog.Core.Models;
using QuietLog.Core.Resources;
using QuietLog.Core.Services;
using Xunit;

namespace QuietLog.Tests;

public sealed class WorkspaceRegressionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "quietlog-workspace-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void LibrarySearch_FindsTitlesSeparateUtterancesAndJapaneseSubstrings()
    {
        var vault = CreateVault();
        var id = vault.SaveMeeting("Onboarding pilot", 90,
            [Speech("The timeline was approved.", 3), Speech("Maya owns the training checklist.", 15)]);
        var japaneseId = vault.SaveMeeting("定例会議", 80, [Speech("議事録を確認しました。", 8)]);

        Assert.Equal(id, Assert.Single(vault.SearchMeetings("onboarding")).Summary.Id);
        var found = Assert.Single(vault.SearchMeetings("timeline checklist"));
        Assert.Equal(id, found.Summary.Id);
        Assert.Contains(found.MatchStart, new TimeSpan?[] { TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(15) });
        Assert.NotNull(found.SegmentId);
        Assert.True(found.Snippet.Contains("timeline") || found.Snippet.Contains("checklist"));
        Assert.Equal(japaneseId, Assert.Single(vault.SearchMeetings("確認")).Summary.Id);
        Assert.Empty(vault.SearchMeetings("... ---"));
    }

    [Fact]
    public void LibraryEdits_UpdateSearchAndDeletionRemovesTranscriptAndIndex()
    {
        var vault = CreateVault();
        var id = vault.SaveMeeting("Original title", 45, [Speech("Review the first draft.", 4)]);
        var line = Assert.Single(vault.GetMeetingSegments(id));

        Assert.True(vault.RenameMeeting(id, "Updated planning"));
        Assert.True(vault.UpdateSegmentText(id, line.Id, "Review the final checklist."));
        Assert.False(vault.UpdateSegmentText(id + 1, line.Id, "Wrong meeting"));
        Assert.Empty(vault.SearchMeetings("original"));
        Assert.Empty(vault.SearchMeetings("draft"));
        Assert.Equal(line.Id, Assert.Single(vault.SearchMeetings("planning checklist")).SegmentId);
        Assert.True(vault.DeleteMeeting(id));
        Assert.Null(vault.GetMeeting(id));
        Assert.Empty(vault.GetMeetingSegments(id));
        Assert.Empty(vault.SearchMeetings("checklist"));
    }

    [Fact]
    public void RemovedText_DoesNotRemainInTheVaultFile()
    {
        var path = Path.Combine(_root, "meetings.db");
        var vault = new VaultDatabaseService(path);
        vault.SaveMeeting("Weekly sync", 20, [Speech("Ordinary planning notes.", 1)]);
        var id = vault.SaveMeeting("Zanzibarquill review", 30,
            [Speech("The xylophagous budget is final.", 2), Speech("Quixotrell owns the follow up.", 5)]);
        var edited = vault.GetMeetingSegments(id).Single(segment => segment.Text.StartsWith("Quixotrell", StringComparison.Ordinal));
        Assert.True(FileContains(path, "quixotrell"));

        Assert.True(vault.UpdateSegmentText(id, edited.Id, "Someone owns the follow up."));
        Assert.True(vault.RenameMeeting(id, "Budget review"));
        Assert.False(FileContains(path, "quixotrell"));
        Assert.False(FileContains(path, "zanzibarquill"));

        Assert.True(vault.DeleteMeeting(id));
        Assert.False(FileContains(path, "xylophagous"));
        Assert.Single(vault.SearchMeetings("planning"));
    }

    [Fact]
    public void VersionOneVault_PurgesTextDeletedBeforeTheUpgrade()
    {
        var path = Path.Combine(_root, "meetings.db");
        var vault = new VaultDatabaseService(path);
        vault.SaveMeeting("Weekly sync", 20, [Speech("Ordinary planning notes.", 1)]);
        var id = vault.SaveMeeting("Budget review", 30, [Speech("The xylophagous budget is final.", 2)]);

        // A version 1 vault deleted rows without FTS5 secure-delete, which leaves the words in the index.
        Execute(path, """
            INSERT INTO MeetingLibraryFts(MeetingLibraryFts, rank) VALUES ('secure-delete', 0);
            INSERT INTO TranscriptSearchFts(TranscriptSearchFts, rank) VALUES ('secure-delete', 0);
            """);
        Assert.True(vault.DeleteMeeting(id));
        Execute(path, "PRAGMA user_version = 1;");
        Assert.True(FileContains(path, "xylophagous"));

        var upgraded = new VaultDatabaseService(path);
        Assert.False(FileContains(path, "xylophagous"));
        Assert.Single(upgraded.SearchMeetings("planning"));
        Assert.Empty(upgraded.SearchMeetings("xylophagous"));
    }

    [Fact]
    public void RecoveredSave_IsIdempotentAndRetainsCaptureTimeAndWarnings()
    {
        var vault = CreateVault();
        var capturedUtc = new DateTime(2026, 12, 3, 10, 45, 0, DateTimeKind.Utc);
        const CaptureWarnings warnings = CaptureWarnings.MicrophoneMissing | CaptureWarnings.Interrupted;
        var id = vault.SaveMeeting("Recovered meeting", 35, [Speech("Confirmed decision", 9)],
            capturedUtc, "session-source", warnings);
        var repeated = vault.SaveMeeting("Duplicate title", 99, [Speech("Duplicate segment", 10)],
            capturedUtc.AddDays(1), "session-source");

        Assert.Equal(id, repeated);
        var meeting = Assert.Single(vault.ListRecentMeetings());
        Assert.Equal(capturedUtc.ToLocalTime(), meeting.CapturedLocalTime);
        Assert.Equal(warnings, meeting.CaptureWarnings);
        Assert.Equal(meeting, vault.GetMeetingBySession("session-source"));
        Assert.Equal("Confirmed decision", Assert.Single(vault.GetMeetingSegments(id)).Text);
    }

    [Fact]
    public void OldVault_MigratesAndLocalizesSavedSpeakerAndPin()
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "legacy;vault.db");
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE Meetings (Id INTEGER PRIMARY KEY AUTOINCREMENT, Title TEXT NOT NULL,
                    CreatedUtc TEXT NOT NULL, DurationSeconds INTEGER NOT NULL DEFAULT 0);
                CREATE TABLE Segments (Id INTEGER PRIMARY KEY AUTOINCREMENT, MeetingId INTEGER NOT NULL, StartSec REAL NOT NULL,
                    EndSec REAL NOT NULL DEFAULT 0, Speaker TEXT NOT NULL, Tag TEXT NULL, Content TEXT NOT NULL,
                    FOREIGN KEY(MeetingId) REFERENCES Meetings(Id) ON DELETE CASCADE);
                CREATE VIRTUAL TABLE SegmentsFts USING fts5(Content, Speaker, Tag, content='Segments', content_rowid='Id');
                CREATE TRIGGER Segments_ai AFTER INSERT ON Segments BEGIN
                    INSERT INTO SegmentsFts(rowid, Content, Speaker, Tag)
                    VALUES (new.Id, new.Content, new.Speaker, COALESCE(new.Tag, ''));
                END;
                INSERT INTO Meetings VALUES (1, 'Review', '2026-11-12T10:00:00.0000000Z', 35);
                INSERT INTO Segments VALUES (1, 1, 4, 7, 'Me', NULL, 'The checklist is ready.');
                INSERT INTO Segments VALUES (2, 1, 6, 6, 'Pin', 'Decision', 'Decision marked.');
                """;
            command.ExecuteNonQuery();
        }

        var vault = new VaultDatabaseService(path);
        Assert.Equal(1, Assert.Single(vault.SearchMeetings("review checklist")).Summary.Id);
        var rows = vault.GetMeetingSegments(1);
        var french = CultureInfo.GetCultureInfo("fr");
        Assert.Equal(TranscriptSpeaker.Me, rows[0].SpeakerKind);
        Assert.Equal(AppStrings.Get(nameof(AppStrings.SpeakerMe), french), rows[0].GetSpeakerLabel(french));
        Assert.Equal(TranscriptPin.Decision, rows[1].PinKind);
        Assert.Equal(AppStrings.Get(nameof(AppStrings.TagDecision), french), rows[1].GetPinLabel(french));
        Assert.Equal(2, new VaultDatabaseService(path).GetMeetingSegments(1).Count);
    }

    [Fact]
    public void Exports_ExcludePinsFromSubtitlesAndPreserveValidUnicodeInWord()
    {
        Directory.CreateDirectory(_root);
        var pin = new TranscriptSegment(TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(6), "Pin", "Pinned action",
            "Action", PinId: TranscriptPin.Action);
        var speech = Speech("A\vB with < & > and 😀", 5);
        var subtitles = ExportService.BuildSrt([pin, speech]);

        Assert.StartsWith("1" + Environment.NewLine + "00:00:05,000", subtitles);
        Assert.DoesNotContain(pin.Text, subtitles);
        var path = Path.Combine(_root, "captured.docx");
        var captured = new DateTime(2026, 11, 12, 10, 0, 0);
        ExportService.WriteDocx(path, "Project <review>", [speech], captured, CultureInfo.GetCultureInfo("en-US"));
        using var archive = ZipFile.OpenRead(path);
        using var documentStream = archive.GetEntry("word/document.xml")!.Open();
        var xml = XDocument.Load(documentStream);
        Assert.Contains("Project <review>", xml.Root!.Value);
        Assert.Contains("< & > and 😀", xml.Root.Value);
        Assert.DoesNotContain("\v", xml.Root.Value);
    }

    [Fact]
    public void RecordingRecovery_ReleasesLeaseAndRepairsAWavWithAnUnflushedHeader()
    {
        using var recorder = new RecordingSessionRepository(_root);
        using var restart = new RecordingSessionRepository(_root);
        var session = recorder.Create("Workspace test", DateTime.UtcNow, "FastTiny", captureMicrophone: false);
        var directory = recorder.GetDirectory(session);
        var audioPath = Path.Combine(directory, RecordingSessionRepository.RemoteFilename);
        using (var wave = new WaveFileWriter(audioPath, new WaveFormat(16_000, 16, 1)))
            wave.Write(new byte[32_000], 0, 32_000);

        using (var partial = new FileStream(audioPath, FileMode.Append))
            partial.Write(new byte[16_001]);

        recorder.Save(session with { Pins = [Speech("A durable pin fixture", 1)] });
        Assert.Empty(restart.FindPending());
        recorder.Release(session);

        var recovered = Assert.Single(restart.FindPending());
        Assert.Single(recovered.Pins);
        Assert.True(restart.TryClaim(recovered));
        Assert.False(recorder.TryClaim(recovered));
        var audio = restart.GetAudio(recovered);
        Assert.NotNull(audio.Remote);
        Assert.True(audio.Remote.WasRepaired);
        Assert.Equal(TimeSpan.FromSeconds(1.5), audio.Remote.Duration);
        Assert.Null(audio.Microphone);
        restart.Delete(recovered);
        Assert.Empty(recorder.FindPending());
        Assert.False(Directory.Exists(directory));
    }

    private VaultDatabaseService CreateVault() => new(Path.Combine(_root, "meetings.db"));

    private static void Execute(string path, string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static bool FileContains(string path, string word)
    {
        SqliteConnection.ClearAllPools();
        return Encoding.Latin1.GetString(File.ReadAllBytes(path)).Contains(word, StringComparison.OrdinalIgnoreCase);
    }

    private static TranscriptSegment Speech(string text, int start) =>
        new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(start + 2), "Remote", text, SpeakerId: TranscriptSpeaker.Remote);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
