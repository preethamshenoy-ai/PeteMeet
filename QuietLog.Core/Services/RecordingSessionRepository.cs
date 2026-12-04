using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using QuietLog.Core.Audio;
using QuietLog.Core.Models;

namespace QuietLog.Core.Services;

public sealed class RecordingSessionRepository : IDisposable
{
    public const string RemoteFilename = "remote_16k.wav";
    public const string MicrophoneFilename = "me_16k.wav";

    private const string MetadataFilename = "session.json";
    private const string StagedMetadataFilename = "session.json.tmp";
    private const string LeaseFilename = "session.lock";
    private const string DeletedFilename = "session.deleted";
    private const string LegacyNameFormat = "yyyyMMdd_HHmmss_fffffff";
    private const int WaveHeaderSize = 46;
    private const int BytesPerSample = 2;

    private readonly string _root;
    private readonly object _gate = new();
    private readonly Dictionary<string, FileStream> _leases = new(StringComparer.Ordinal);

    public RecordingSessionRepository(string? root = null)
    {
        _root = Path.GetFullPath(root ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuietLog", "Sessions"));
    }

    public RecordingSession Create(string title, DateTime startedUtc, string modelProfile, bool captureMicrophone,
        bool captureSystemAudio = true)
    {
        var session = new RecordingSession(Guid.NewGuid().ToString("N"), title, startedUtc.ToUniversalTime(),
            modelProfile, captureMicrophone, null, Array.Empty<TranscriptSegment>(), CaptureSystemAudio: captureSystemAudio);
        Directory.CreateDirectory(GetDirectory(session));
        if (!TryClaim(session)) throw new IOException("Could not claim the new recording folder.");
        try
        {
            Save(session);
            return session;
        }
        catch
        {
            Release(session);
            throw;
        }
    }

    public string GetDirectory(RecordingSession session) => GetDirectory(session.Id);

    public bool TryClaim(RecordingSession session)
    {
        lock (_gate)
        {
            if (_leases.ContainsKey(session.Id)) return true;
            var directory = GetDirectory(session);
            if (!IsSafeDirectory(directory) || File.Exists(Path.Combine(directory, DeletedFilename))) return false;

            var lease = TryOpenLease(directory);
            if (lease == null) return false;
            if (File.Exists(Path.Combine(directory, DeletedFilename)))
            {
                lease.Dispose();
                return false;
            }

            _leases.Add(session.Id, lease);
            return true;
        }
    }

    public void Save(RecordingSession session)
    {
        lock (_gate)
        {
            if (!TryClaim(session)) throw new IOException("The recording is no longer available for editing.");
            var directory = GetDirectory(session);
            var stagedPath = Path.Combine(directory, StagedMetadataFilename);
            DeleteManagedFile(stagedPath);
            using (var stream = new FileStream(stagedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, session);
                stream.Flush(flushToDisk: true);
            }
            File.Move(stagedPath, Path.Combine(directory, MetadataFilename), overwrite: true);
        }
    }

    public IReadOnlyList<RecordingSession> FindPending()
    {
        if (!Directory.Exists(_root)) return Array.Empty<RecordingSession>();
        var sessions = new List<RecordingSession>();
        foreach (var directory in Directory.EnumerateDirectories(_root))
        {
            var id = Path.GetFileName(directory);
            if (!IsSessionId(id) || !IsSafeDirectory(directory)) continue;
            lock (_gate)
            {
                if (_leases.ContainsKey(id)) continue;
                if (File.Exists(Path.Combine(directory, DeletedFilename)))
                {
                    TryFinishDeletion(directory);
                    continue;
                }
                if (!HasTrackFile(directory, RemoteFilename) && !HasTrackFile(directory, MicrophoneFilename) &&
                    !File.Exists(Path.Combine(directory, MetadataFilename)) &&
                    !File.Exists(Path.Combine(directory, StagedMetadataFilename))) continue;

                using var inspection = TryOpenLease(directory);
                if (inspection == null || File.Exists(Path.Combine(directory, DeletedFilename))) continue;
                var session = ReadSession(directory, id);
                if (session.Pins.Count > 0 || HasTrackFile(directory, RemoteFilename) || HasTrackFile(directory, MicrophoneFilename))
                    sessions.Add(session);
            }
        }

        return sessions.OrderByDescending(s => s.StartedUtc).ToList();
    }

    public RecordingSessionAudio GetAudio(RecordingSession session)
    {
        lock (_gate)
        {
            if (!TryClaim(session)) throw new IOException("The recording is no longer available for recovery.");
            var directory = GetDirectory(session);
            var (remote, remoteUnusable) = OpenTrack(Path.Combine(directory, RemoteFilename));
            var (microphone, microphoneUnusable) = OpenTrack(Path.Combine(directory, MicrophoneFilename));
            return new RecordingSessionAudio(remote, microphone, remoteUnusable || microphoneUnusable);
        }
    }

    public void Release(RecordingSession session)
    {
        lock (_gate)
        {
            if (_leases.Remove(session.Id, out var lease)) lease.Dispose();
        }
    }

    public void Delete(RecordingSession session)
    {
        lock (_gate)
        {
            var directory = GetDirectory(session);
            if (!Directory.Exists(directory)) return;
            if (!IsSafeDirectory(directory)) throw new IOException("The recording folder could not be accessed safely.");

            var marker = Path.Combine(directory, DeletedFilename);
            if (!File.Exists(marker))
            {
                if (!TryClaim(session)) throw new IOException("The recording is currently open.");
                using var stream = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Flush(flushToDisk: true);
            }
            Release(session);
            FinishDeletion(directory);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (var lease in _leases.Values) lease.Dispose();
            _leases.Clear();
        }
    }

    private string GetDirectory(string id)
    {
        if (!IsSessionId(id)) throw new ArgumentException("Invalid recording session ID.", nameof(id));
        return Path.Combine(_root, id);
    }

    private static bool IsSessionId(string id) => Guid.TryParseExact(id, "N", out _) || TryGetLegacyDate(id, out _);

    private static bool TryGetLegacyDate(string id, out DateTime started) => DateTime.TryParseExact(id,
        LegacyNameFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out started);

    private static bool IsSafeDirectory(string directory) => Directory.Exists(directory) &&
        (File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0;

    private static FileStream? TryOpenLease(string directory)
    {
        var path = Path.Combine(directory, LeaseFilename);
        try
        {
            if (IsReparsePoint(path)) return null;
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static RecordingSession ReadSession(string directory, string id)
    {
        foreach (var name in new[] { MetadataFilename, StagedMetadataFilename })
        {
            var path = Path.Combine(directory, name);
            if (!File.Exists(path) || IsReparsePoint(path)) continue;
            try
            {
                using var stream = File.OpenRead(path);
                var session = JsonSerializer.Deserialize<RecordingSession>(stream);
                if (session != null && session.Id == id && session.Pins != null && session.Title != null)
                    return session;
            }
            catch (JsonException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        var started = TryGetLegacyDate(id, out var legacyDate) ? legacyDate : Directory.GetCreationTimeUtc(directory);
        return new RecordingSession(id, string.Empty, started, null, true, null, Array.Empty<TranscriptSegment>(),
            Interrupted: true, IsLegacy: true);
    }

    private static bool HasTrackFile(string directory, string name)
    {
        var path = Path.Combine(directory, name);
        return File.Exists(path) && !IsReparsePoint(path) && new FileInfo(path).Length != WaveHeaderSize;
    }

    private static (RecordingAudioTrack? Track, bool Unusable) OpenTrack(string path)
    {
        if (!File.Exists(path)) return (null, false);
        try
        {
            if (IsReparsePoint(path)) return (null, true);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            Span<byte> header = stackalloc byte[WaveHeaderSize];
            var headerLength = stream.ReadAtLeast(header, 44, throwOnEndOfStream: false);
            if (headerLength < 44 || !header[..4].SequenceEqual("RIFF"u8) ||
                !header[8..16].SequenceEqual("WAVEfmt "u8)) return (null, true);

            var formatSize = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
            if (formatSize is not (16 or 18) ||
                BinaryPrimitives.ReadUInt16LittleEndian(header[20..]) != 1 ||
                BinaryPrimitives.ReadUInt16LittleEndian(header[22..]) != 1 ||
                BinaryPrimitives.ReadUInt32LittleEndian(header[24..]) != SpeechTrackWriter.TargetSampleRate ||
                BinaryPrimitives.ReadUInt32LittleEndian(header[28..]) != SpeechTrackWriter.TargetSampleRate * BytesPerSample ||
                BinaryPrimitives.ReadUInt16LittleEndian(header[32..]) != BytesPerSample ||
                BinaryPrimitives.ReadUInt16LittleEndian(header[34..]) != BytesPerSample * 8) return (null, true);

            var dataOffset = 20 + (int)formatSize;
            var sampleOffset = dataOffset + 8;
            if (headerLength < sampleOffset || !header.Slice(dataOffset, 4).SequenceEqual("data"u8)) return (null, true);
            var available = stream.Length - sampleOffset;
            var usable = available - available % BytesPerSample;
            if (available == 0) return (null, false);
            if (usable == 0 || usable > uint.MaxValue - sampleOffset) return (null, true);

            var riffSize = (uint)(sampleOffset + usable - 8);
            var repaired = available != usable || BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) != riffSize ||
                BinaryPrimitives.ReadUInt32LittleEndian(header[(dataOffset + 4)..]) != usable;
            if (repaired)
            {
                if (available != usable) stream.SetLength(sampleOffset + usable);
                BinaryPrimitives.WriteUInt32LittleEndian(header[4..], riffSize);
                BinaryPrimitives.WriteUInt32LittleEndian(header[(dataOffset + 4)..], (uint)usable);
                stream.Position = 0;
                stream.Write(header[..sampleOffset]);
                stream.Flush(flushToDisk: true);
            }

            var duration = TimeSpan.FromSeconds(usable / (double)(SpeechTrackWriter.TargetSampleRate * BytesPerSample));
            return (new RecordingAudioTrack(path, duration, repaired), false);
        }
        catch (IOException) { return (null, true); }
        catch (UnauthorizedAccessException) { return (null, true); }
    }

    private static bool IsReparsePoint(string path) => File.Exists(path) &&
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static void TryFinishDeletion(string directory)
    {
        try { FinishDeletion(directory); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void FinishDeletion(string directory)
    {
        using (var lease = TryOpenLease(directory))
        {
            if (lease == null) throw new IOException("The recording files could not be opened for cleanup.");
            foreach (var filename in new[] { RemoteFilename, MicrophoneFilename, MetadataFilename, StagedMetadataFilename })
                DeleteManagedFile(Path.Combine(directory, filename));
        }

        DeleteManagedFile(Path.Combine(directory, LeaseFilename));
        var marker = Path.Combine(directory, DeletedFilename);
        if (Directory.EnumerateFileSystemEntries(directory).Any(path => path != marker))
            throw new IOException("The recording folder contains files Sotto did not create.");
        DeleteManagedFile(marker);
        Directory.Delete(directory);
    }

    private static void DeleteManagedFile(string path) => File.Delete(path);
}
