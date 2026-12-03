using System.Globalization;
using Microsoft.Data.Sqlite;
using QuietLog.Core.Models;
using QuietLog.Core.Resources;
using QuietLog.Core.Utilities;

namespace QuietLog.Core.Services;

public sealed class VaultDatabaseService
{
    private const int SchemaVersion = 2;
    private const int MaxPageSize = 200;
    private const string MeetingColumns = "m.Id, m.Title, COALESCE(m.CapturedUtc, m.CreatedUtc), m.DurationSeconds, m.CaptureWarnings";
    private const string SegmentColumns = "Id, StartSec, EndSec, Speaker, Content, Tag, SpeakerId, PinId";
    private readonly string _connectionString;

    public VaultDatabaseService(string? customDbPath = null)
    {
        var databasePath = string.IsNullOrWhiteSpace(customDbPath)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuietLog", "Vault", "quietlog.db")
            : Path.GetFullPath(customDbPath);
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            ForeignKeys = true,
            DefaultTimeout = 5
        }.ToString();
        InitializeSchema();
    }

    private void InitializeSchema()
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version;";
        var existingVersion = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        if (existingVersion == SchemaVersion)
            return;
        if (existingVersion > SchemaVersion)
            throw new InvalidDataException("This vault was created by a newer version of QuietLog.");

        if (existingVersion < 1)
            CreateVersionOne(connection, transaction, command);

        // Version 2: FTS5 normally keeps a deleted or edited row's words in its index until a later
        // merge, so a deleted meeting or corrected line could still be read from the vault file.
        // Secure-delete removes them at once; optimize purges what earlier versions left behind.
        command.CommandText = """
            INSERT INTO MeetingLibraryFts(MeetingLibraryFts, rank) VALUES ('secure-delete', 1);
            INSERT INTO TranscriptSearchFts(TranscriptSearchFts, rank) VALUES ('secure-delete', 1);
            INSERT INTO MeetingLibraryFts(MeetingLibraryFts) VALUES ('optimize');
            INSERT INTO TranscriptSearchFts(TranscriptSearchFts) VALUES ('optimize');
            """;
        command.ExecuteNonQuery();

        command.CommandText = $"PRAGMA user_version = {SchemaVersion};";
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private static void CreateVersionOne(SqliteConnection connection, SqliteTransaction transaction, SqliteCommand command)
    {
        // Create the original schema for new vaults, then migrate both new and existing vaults
        // in the same transaction as the search index backfill.
        command.CommandText = """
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
            ALTER TABLE Meetings ADD COLUMN CapturedUtc TEXT NULL;
            ALTER TABLE Meetings ADD COLUMN SourceSessionId TEXT NULL;
            ALTER TABLE Meetings ADD COLUMN CaptureWarnings INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE Segments ADD COLUMN SpeakerId INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE Segments ADD COLUMN PinId INTEGER NOT NULL DEFAULT 0;
            CREATE UNIQUE INDEX Meetings_SourceSessionId
                ON Meetings(SourceSessionId) WHERE SourceSessionId IS NOT NULL;
            CREATE INDEX Segments_MeetingOrder ON Segments(MeetingId, StartSec, Id);
            CREATE VIRTUAL TABLE MeetingLibraryFts USING fts5(
                Title, Transcript, tokenize="unicode61 categories 'L* N* Co Mn Mc Me'"
            );
            CREATE VIRTUAL TABLE TranscriptSearchFts USING fts5(
                MeetingScope, Content, tokenize="unicode61 categories 'L* N* Co Mn Mc Me'"
            );
            DROP TRIGGER IF EXISTS Segments_ai;
            DROP TABLE IF EXISTS SegmentsFts;
            """;
        command.ExecuteNonQuery();

        command.CommandText = "SELECT Id, Title FROM Meetings;";
        var existingMeetings = new List<(long Id, string Title)>();
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
                existingMeetings.Add((reader.GetInt64(0), reader.GetString(1)));
        }

        foreach (var meeting in existingMeetings)
        {
            var segments = ReadSegments(connection, transaction, meeting.Id);
            foreach (var segment in segments)
                IndexSegment(connection, transaction, meeting.Id, segment);
            IndexMeeting(connection, transaction, meeting.Id, meeting.Title, segments);
        }
    }

    public long SaveMeeting(
        string title,
        int durationSeconds,
        IEnumerable<TranscriptSegment> segments,
        DateTime? capturedUtc = null,
        string? sourceSessionId = null,
        CaptureWarnings captureWarnings = CaptureWarnings.None)
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        sourceSessionId = string.IsNullOrWhiteSpace(sourceSessionId) ? null : sourceSessionId.Trim();
        if (sourceSessionId != null)
        {
            command.CommandText = "SELECT Id FROM Meetings WHERE SourceSessionId = $session;";
            command.Parameters.AddWithValue("$session", sourceSessionId);
            if (command.ExecuteScalar() is long savedId)
                return savedId;
        }

        var savedUtc = DateTime.UtcNow;
        var captureTime = capturedUtc ?? savedUtc;
        captureTime = captureTime.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(captureTime, DateTimeKind.Utc)
            : captureTime.ToUniversalTime();
        title = SanitizeTitle(title);
        command.CommandText = """
            INSERT INTO Meetings (Title, CreatedUtc, DurationSeconds, CapturedUtc, SourceSessionId, CaptureWarnings)
            VALUES ($title, $created, $duration, $captured, $sourceSessionId, $warnings)
            RETURNING Id;
            """;
        command.Parameters.Clear();
        command.Parameters.AddWithValue("$title", title);
        command.Parameters.AddWithValue("$created", savedUtc.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$duration", Math.Max(0, durationSeconds));
        command.Parameters.AddWithValue("$captured", captureTime.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$sourceSessionId", (object?)sourceSessionId ?? DBNull.Value);
        command.Parameters.AddWithValue("$warnings", (int)captureWarnings);
        var meetingId = (long)command.ExecuteScalar()!;

        command.CommandText = """
            INSERT INTO Segments (MeetingId, StartSec, EndSec, Speaker, Tag, Content, SpeakerId, PinId)
            VALUES ($meeting, $start, $end, $speaker, $tag, $content, $speakerId, $pinId)
            RETURNING Id;
            """;
        command.Parameters.Clear();
        command.Parameters.AddWithValue("$meeting", meetingId);
        var start = command.Parameters.Add("$start", SqliteType.Real);
        var end = command.Parameters.Add("$end", SqliteType.Real);
        var speaker = command.Parameters.Add("$speaker", SqliteType.Text);
        var tag = command.Parameters.Add("$tag", SqliteType.Text);
        var content = command.Parameters.Add("$content", SqliteType.Text);
        var speakerId = command.Parameters.Add("$speakerId", SqliteType.Integer);
        var pinId = command.Parameters.Add("$pinId", SqliteType.Integer);
        var savedSegments = new List<TranscriptSegment>();
        foreach (var segment in segments)
        {
            start.Value = segment.Start.TotalSeconds;
            end.Value = segment.End.TotalSeconds;
            speaker.Value = segment.Speaker;
            tag.Value = (object?)segment.Tag ?? DBNull.Value;
            content.Value = segment.Text;
            speakerId.Value = (int)segment.SpeakerKind;
            pinId.Value = (int)segment.PinKind;
            var id = (long)command.ExecuteScalar()!;
            var saved = segment with { Id = id };
            IndexSegment(connection, transaction, meetingId, saved);
            savedSegments.Add(saved);
        }

        IndexMeeting(connection, transaction, meetingId, title, savedSegments);
        transaction.Commit();
        return meetingId;
    }

    public List<MeetingSummary> ListRecentMeetings(
        string? rawQuery = null,
        CultureInfo? displayCulture = null,
        int? limit = null,
        int offset = 0)
    {
        if (!string.IsNullOrWhiteSpace(rawQuery))
            return SearchMeetings(rawQuery, limit ?? MaxPageSize, offset, displayCulture).Select(result => result.Summary).ToList();

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {MeetingColumns} FROM Meetings m
            ORDER BY COALESCE(m.CapturedUtc, m.CreatedUtc) DESC, m.Id DESC
            LIMIT $limit OFFSET $offset;
            """;
        command.Parameters.AddWithValue("$limit", limit.HasValue ? Math.Clamp(limit.Value, 0, MaxPageSize) : -1);
        command.Parameters.AddWithValue("$offset", Math.Max(0, offset));
        return ReadMeetingList(command, displayCulture ?? CultureInfo.CurrentCulture);
    }

    public List<MeetingSearchResult> SearchMeetings(
        string query,
        int limit = 50,
        int offset = 0,
        CultureInfo? displayCulture = null)
    {
        var terms = FtsQuerySanitizer.GetLibraryQueryTerms(query);
        if (terms.Length == 0 || limit <= 0)
            return [];

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {MeetingColumns}
            FROM MeetingLibraryFts
            JOIN Meetings m ON m.Id = MeetingLibraryFts.rowid
            WHERE MeetingLibraryFts MATCH $query
            ORDER BY COALESCE(m.CapturedUtc, m.CreatedUtc) DESC, m.Id DESC
            LIMIT $limit OFFSET $offset;
            """;
        command.Parameters.AddWithValue("$query", FtsQuerySanitizer.BuildLibraryMatchQuery(terms, " AND "));
        command.Parameters.AddWithValue("$limit", Math.Min(limit, MaxPageSize));
        command.Parameters.AddWithValue("$offset", Math.Max(0, offset));
        var matches = ReadMeetingList(command, displayCulture ?? CultureInfo.CurrentCulture);
        if (matches.Count == 0)
            return [];

        command.CommandText = """
            SELECT s.Content, s.StartSec, s.Id
            FROM TranscriptSearchFts
            JOIN Segments s ON s.Id = TranscriptSearchFts.rowid
            WHERE TranscriptSearchFts MATCH $query
            ORDER BY bm25(TranscriptSearchFts, 0, 1), s.StartSec, s.Id
            LIMIT 1;
            """;
        command.Parameters.Clear();
        var queryParameter = command.Parameters.Add("$query", SqliteType.Text);
        var excerptQuery = FtsQuerySanitizer.BuildLibraryMatchQuery(terms, " OR ");
        var results = new List<MeetingSearchResult>(matches.Count);
        foreach (var meeting in matches)
        {
            queryParameter.Value = $"MeetingScope : \"{MeetingScope(meeting.Id)}\" AND Content : ({excerptQuery})";
            using var reader = command.ExecuteReader();
            results.Add(reader.Read()
                ? new MeetingSearchResult(meeting, CreateSnippet(reader.GetString(0), terms), TimeSpan.FromSeconds(reader.GetDouble(1)), reader.GetInt64(2))
                : new MeetingSearchResult(meeting, meeting.Title));
        }
        return results;
    }

    public MeetingSummary? GetMeeting(long meetingId, CultureInfo? displayCulture = null)
        => GetMeetingBy("m.Id", meetingId, displayCulture);

    public MeetingSummary? GetMeetingBySession(string sessionId, CultureInfo? displayCulture = null)
        => GetMeetingBy("m.SourceSessionId", sessionId.Trim(), displayCulture);

    private MeetingSummary? GetMeetingBy(string columnName, object value, CultureInfo? displayCulture)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {MeetingColumns} FROM Meetings m WHERE {columnName} = $value;";
        command.Parameters.AddWithValue("$value", value);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadMeeting(reader, displayCulture ?? CultureInfo.CurrentCulture) : null;
    }

    public bool RenameMeeting(long meetingId, string title)
    {
        title = SanitizeTitle(title);
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE Meetings SET Title = $title WHERE Id = $id;";
        command.Parameters.AddWithValue("$id", meetingId);
        command.Parameters.AddWithValue("$title", title);
        if (command.ExecuteNonQuery() == 0)
            return false;

        command.CommandText = "UPDATE MeetingLibraryFts SET Title = $title WHERE rowid = $id;";
        command.Parameters["$title"].Value = FtsQuerySanitizer.NormalizeLibraryText(title);
        command.ExecuteNonQuery();
        transaction.Commit();
        return true;
    }

    public bool DeleteMeeting(long meetingId)
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DELETE FROM TranscriptSearchFts WHERE rowid IN (SELECT Id FROM Segments WHERE MeetingId = $id);
            DELETE FROM MeetingLibraryFts WHERE rowid = $id;
            DELETE FROM Meetings WHERE Id = $id RETURNING Id;
            """;
        command.Parameters.AddWithValue("$id", meetingId);
        var deleted = command.ExecuteScalar() is long;
        transaction.Commit();
        return deleted;
    }

    public bool UpdateSegmentText(long meetingId, long segmentId, string text)
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE Segments SET Content = $text WHERE MeetingId = $meeting AND Id = $segment;";
        command.Parameters.AddWithValue("$meeting", meetingId);
        command.Parameters.AddWithValue("$segment", segmentId);
        command.Parameters.AddWithValue("$text", text.Trim());
        if (command.ExecuteNonQuery() == 0)
            return false;

        var segments = ReadSegments(connection, transaction, meetingId);
        IndexSegment(connection, transaction, meetingId, segments.First(segment => segment.Id == segmentId));
        command.Parameters.Clear();
        command.CommandText = "UPDATE MeetingLibraryFts SET Transcript = $content WHERE rowid = $meeting;";
        command.Parameters.AddWithValue("$meeting", meetingId);
        command.Parameters.AddWithValue("$content", IndexableTranscript(segments));
        command.ExecuteNonQuery();
        transaction.Commit();
        return true;
    }

    public List<TranscriptSegment> GetMeetingSegments(long meetingId)
    {
        using var connection = OpenConnection();
        return ReadSegments(connection, null, meetingId);
    }

    private static List<TranscriptSegment> ReadSegments(SqliteConnection connection, SqliteTransaction? transaction, long meetingId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT {SegmentColumns} FROM Segments WHERE MeetingId = $meeting ORDER BY StartSec, Id;";
        command.Parameters.AddWithValue("$meeting", meetingId);
        var segments = new List<TranscriptSegment>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            segments.Add(new TranscriptSegment(
                TimeSpan.FromSeconds(reader.GetDouble(1)),
                TimeSpan.FromSeconds(reader.GetDouble(2)),
                reader.GetString(3),
                reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetInt64(0),
                (TranscriptSpeaker)reader.GetInt32(6),
                (TranscriptPin)reader.GetInt32(7)));
        }
        return segments;
    }

    private static List<MeetingSummary> ReadMeetingList(SqliteCommand command, CultureInfo culture)
    {
        using var reader = command.ExecuteReader();
        var meetings = new List<MeetingSummary>();
        while (reader.Read())
            meetings.Add(ReadMeeting(reader, culture));
        return meetings;
    }

    private static MeetingSummary ReadMeeting(SqliteDataReader reader, CultureInfo culture)
    {
        var capturedLocal = DateTime.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToLocalTime();
        return new MeetingSummary(reader.GetInt64(0), reader.GetString(1), capturedLocal.ToString("g", culture),
            reader.GetInt32(3), capturedLocal, (CaptureWarnings)reader.GetInt32(4));
    }

    private static void IndexMeeting(SqliteConnection connection, SqliteTransaction transaction, long meetingId, string title,
        IReadOnlyList<TranscriptSegment> segments)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO MeetingLibraryFts(rowid, Title, Transcript) VALUES ($id, $title, $transcript);";
        command.Parameters.AddWithValue("$id", meetingId);
        command.Parameters.AddWithValue("$title", FtsQuerySanitizer.NormalizeLibraryText(title));
        command.Parameters.AddWithValue("$transcript", IndexableTranscript(segments));
        command.ExecuteNonQuery();
    }

    private static void IndexSegment(SqliteConnection connection, SqliteTransaction transaction, long meetingId, TranscriptSegment segment)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT OR REPLACE INTO TranscriptSearchFts(rowid, MeetingScope, Content) VALUES ($id, $scope, $text);";
        command.Parameters.AddWithValue("$id", segment.Id);
        command.Parameters.AddWithValue("$scope", MeetingScope(meetingId));
        command.Parameters.AddWithValue("$text", IndexableSegment(segment));
        command.ExecuteNonQuery();
    }

    private static string IndexableTranscript(IEnumerable<TranscriptSegment> segments)
        => string.Join(" ", segments.Select(IndexableSegment));

    private static string IndexableSegment(TranscriptSegment segment)
        => FtsQuerySanitizer.NormalizeLibraryText($"{segment.Text} {segment.Speaker} {segment.Tag} {segment.GetPinLabel(CultureInfo.InvariantCulture)}");

    private static string MeetingScope(long id) => $"meeting{id.ToString(CultureInfo.InvariantCulture)}";

    private static string SanitizeTitle(string title)
        => string.IsNullOrWhiteSpace(title) ? AppStrings.UntitledMeeting : title.Trim();

    private static string CreateSnippet(string text, IReadOnlyList<string> terms)
    {
        const int maximumLength = 160;
        if (text.Length <= maximumLength)
            return text;

        const CompareOptions compareOptions = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth;
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        var match = terms.Select(term => compare.IndexOf(text, term, compareOptions)).Where(index => index >= 0).DefaultIfEmpty(0).Min();
        var start = Math.Clamp(match - 45, 0, text.Length - maximumLength);
        var end = start + maximumLength;
        if (start > 0 && char.IsLowSurrogate(text[start]))
            start--;
        if (end < text.Length && char.IsLowSurrogate(text[end]))
            end--;
        return (start > 0 ? "…" : "") + text[start..end].Trim() + (end < text.Length ? "…" : "");
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA secure_delete = ON;";
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
