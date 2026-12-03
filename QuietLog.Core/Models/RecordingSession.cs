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
    bool IsLegacy = false);

public sealed record RecordingAudioTrack(string Path, TimeSpan Duration, bool WasRepaired);

public sealed record RecordingSessionAudio(
    RecordingAudioTrack? Remote,
    RecordingAudioTrack? Microphone,
    bool HasUnusableTracks);
