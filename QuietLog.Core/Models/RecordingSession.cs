namespace QuietLog.Core.Models;

public sealed record RecordingSession(
    string Id,
    string Title,
    DateTime StartedUtc,
    string? ModelProfile,
    bool CaptureMicrophone,
    TimeSpan? Duration,
    IReadOnlyList<TranscriptSegment> Pins,
    bool Interrupted = false,
    bool IsLegacy = false,
    // Whether the person chose to record system audio. Sessions saved before this field existed read as true.
    bool CaptureSystemAudio = true);

public sealed record RecordingAudioTrack(string Path, TimeSpan Duration, bool WasRepaired);

public sealed record RecordingSessionAudio(
    RecordingAudioTrack? Remote,
    RecordingAudioTrack? Microphone,
    bool HasUnusableTracks);
