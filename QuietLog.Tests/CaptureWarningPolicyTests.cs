using System.Text.Json;
using System.Text.Json.Nodes;
using QuietLog.Core.Models;
using QuietLog.Core.Policies;
using QuietLog.Core.Services;
using Xunit;

namespace QuietLog.Tests;

public sealed class CaptureWarningPolicyTests : IDisposable
{
    private static readonly RecordingAudioTrack Track = new("track.wav", TimeSpan.FromMinutes(1), WasRepaired: false);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "quietlog-warnings-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void MicrophoneTurnedOff_SystemAudioWithSpeech_HasNoWarning()
    {
        var warnings = CaptureWarningPolicy.Evaluate(Session(microphone: false, systemAudio: true),
            new RecordingSessionAudio(Track, null, false), remoteSegmentCount: 11, microphoneSegmentCount: 0);

        Assert.Equal(CaptureWarnings.None, warnings);
    }

    [Fact]
    public void SystemAudioTurnedOff_MicrophoneWithSpeech_HasNoWarning()
    {
        var warnings = CaptureWarningPolicy.Evaluate(Session(microphone: true, systemAudio: false),
            new RecordingSessionAudio(null, Track, false), remoteSegmentCount: 0, microphoneSegmentCount: 4);

        Assert.Equal(CaptureWarnings.None, warnings);
    }

    [Fact]
    public void ChosenSourceWithoutSpeech_IsStillReported()
    {
        var silentMicrophone = CaptureWarningPolicy.Evaluate(Session(microphone: true, systemAudio: true),
            new RecordingSessionAudio(Track, Track, false), remoteSegmentCount: 6, microphoneSegmentCount: 0);
        var missingSystemAudio = CaptureWarningPolicy.Evaluate(Session(microphone: true, systemAudio: true),
            new RecordingSessionAudio(null, Track, false), remoteSegmentCount: 0, microphoneSegmentCount: 3);
        var nothing = CaptureWarningPolicy.Evaluate(Session(microphone: true, systemAudio: true),
            new RecordingSessionAudio(Track, Track, true), remoteSegmentCount: 0, microphoneSegmentCount: 0);

        Assert.Equal(CaptureWarnings.MicrophoneMissing, silentMicrophone);
        Assert.Equal(CaptureWarnings.RemoteMissing, missingSystemAudio);
        Assert.Equal(CaptureWarnings.RemoteMissing | CaptureWarnings.MicrophoneMissing | CaptureWarnings.Interrupted |
            CaptureWarnings.NoSpeech, nothing);
    }

    [Fact]
    public void SystemAudioChoice_SurvivesRestart_AndOlderSessionsReadAsRecorded()
    {
        using (var recorder = new RecordingSessionRepository(_root))
        {
            var session = recorder.Create("Microphone only", DateTime.UtcNow, "FastTiny",
                captureMicrophone: true, captureSystemAudio: false);
            recorder.Save(session with { Pins = [Pin()] });
        }

        using (var restart = new RecordingSessionRepository(_root))
        {
            var recovered = Assert.Single(restart.FindPending());
            Assert.False(recovered.CaptureSystemAudio);
            Assert.True(recovered.CaptureMicrophone);
        }

        var saved = JsonSerializer.SerializeToNode(Session(microphone: true, systemAudio: false))!.AsObject();
        Assert.True(saved.Remove(nameof(RecordingSession.CaptureSystemAudio)));
        var older = JsonSerializer.Deserialize<RecordingSession>(saved.ToJsonString())!;
        Assert.True(older.CaptureSystemAudio);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static RecordingSession Session(bool microphone, bool systemAudio) =>
        new(Guid.NewGuid().ToString("N"), "Warning test", DateTime.UtcNow, "FastTiny", microphone, null, [],
            CaptureSystemAudio: systemAudio);

    private static TranscriptSegment Pin() =>
        new(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2), "Pin", "Decision", "Decision",
            SpeakerId: TranscriptSpeaker.Pin, PinId: TranscriptPin.Decision);
}
