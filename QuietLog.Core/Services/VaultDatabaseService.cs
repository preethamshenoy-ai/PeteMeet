using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using QuietLog.Core.Models;
using QuietLog.Core.Resources;
using QuietLog.Core.Utilities;

namespace QuietLog.Core.Services;

public sealed class VaultDatabaseService
{
    private readonly string _connectionString;

    public VaultDatabaseService(string? customDbPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customDbPath))
        {
            var dir = Path.GetDirectoryName(customDbPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            _connectionString = $"Data Source={customDbPath}";
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var dbDir = Path.Combine(appData, "QuietLog", "Vault");
            Directory.CreateDirectory(dbDir);
            _connectionString = $"Data Source={Path.Combine(dbDir, "quietlog.db")}";
        }
        InitializeSchema();
    }

    private void InitializeSchema()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Meetings (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Title TEXT NOT NULL,
                CreatedUtc TEXT NOT NULL,
                DurationSeconds INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS Segments (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                MeetingId INTEGER NOT NULL,
                StartSec REAL NOT NULL,
                EndSec REAL NOT NULL DEFAULT 0,
                Speaker TEXT NOT NULL,
                Tag TEXT NULL,
                Content TEXT NOT NULL,
                FOREIGN KEY(MeetingId) REFERENCES Meetings(Id) ON DELETE CASCADE
            );
            CREATE VIRTUAL TABLE IF NOT EXISTS SegmentsFts USING fts5(
                Content, Speaker, Tag, content='Segments', content_rowid='Id'
            );
            CREATE TRIGGER IF NOT EXISTS Segments_ai AFTER INSERT ON Segments BEGIN
                INSERT INTO SegmentsFts(rowid, Content, Speaker, Tag)
                VALUES (new.Id, new.Content, new.Speaker, COALESCE(new.Tag, ''));
            END;
            """;
        cmd.ExecuteNonQuery();
    }

    public long SaveMeeting(string title, int durationSeconds, IEnumerable<TranscriptSegment> segments)
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();

        long meetingId;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO Meetings (Title, CreatedUtc, DurationSeconds) VALUES ($t, $c, $d); SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$t", string.IsNullOrWhiteSpace(title) ? AppStrings.UntitledMeeting : title.Trim());
            cmd.Parameters.AddWithValue("$c", DateTime.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$d", Math.Max(0, durationSeconds));
            meetingId = (long)(cmd.ExecuteScalar() ?? 0L);
        }

        using (var segCmd = conn.CreateCommand())
        {
            segCmd.Transaction = tx;
            segCmd.CommandText = "INSERT INTO Segments (MeetingId, StartSec, EndSec, Speaker, Tag, Content) VALUES ($m, $s, $e, $sp, $tag, $c);";
            var pM = segCmd.Parameters.Add("$m", SqliteType.Integer);
            var pS = segCmd.Parameters.Add("$s", SqliteType.Real);
            var pE = segCmd.Parameters.Add("$e", SqliteType.Real);
            var pSp = segCmd.Parameters.Add("$sp", SqliteType.Text);
            var pTag = segCmd.Parameters.Add("$tag", SqliteType.Text);
            var pC = segCmd.Parameters.Add("$c", SqliteType.Text);

            foreach (var seg in segments)
            {
                pM.Value = meetingId;
                pS.Value = seg.Start.TotalSeconds;
                pE.Value = seg.End.TotalSeconds;
                pSp.Value = seg.Speaker;
                pTag.Value = (object?)seg.Tag ?? DBNull.Value;
                pC.Value = seg.Text;
                segCmd.ExecuteNonQuery();
            }
        }

        tx.Commit();
        return meetingId;
    }

    public List<MeetingSummary> ListRecentMeetings(string? rawQuery = null, CultureInfo? displayCulture = null)
    {
        var culture = displayCulture ?? CultureInfo.CurrentCulture;
        var list = new List<MeetingSummary>();
        var safeQuery = FtsQuerySanitizer.BuildSafeMatchQuery(rawQuery);

        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();

        if (safeQuery == null)
        {
            cmd.CommandText = "SELECT Id, Title, CreatedUtc, DurationSeconds FROM Meetings ORDER BY Id DESC LIMIT 50;";
        }
        else
        {
            cmd.CommandText = """
                SELECT DISTINCT m.Id, m.Title, m.CreatedUtc, m.DurationSeconds
                FROM SegmentsFts f
                JOIN Segments s ON s.Id = f.rowid
                JOIN Meetings m ON m.Id = s.MeetingId
                WHERE SegmentsFts MATCH $q
                ORDER BY m.Id DESC
                LIMIT 50;
                """;
            cmd.Parameters.AddWithValue("$q", safeQuery);
        }

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var dt = DateTime.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                .ToLocalTime()
                .ToString("g", culture);
            list.Add(new MeetingSummary(reader.GetInt64(0), reader.GetString(1), dt, reader.GetInt32(3)));
        }
        return list;
    }

    public List<TranscriptSegment> GetMeetingSegments(long meetingId)
    {
        var list = new List<TranscriptSegment>();
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT StartSec, EndSec, Speaker, Content, Tag FROM Segments WHERE MeetingId = $m ORDER BY StartSec ASC;";
        cmd.Parameters.AddWithValue("$m", meetingId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new TranscriptSegment(
                TimeSpan.FromSeconds(reader.GetDouble(0)),
                TimeSpan.FromSeconds(reader.GetDouble(1)),
                reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4)));
        }
        return list;
    }
}
