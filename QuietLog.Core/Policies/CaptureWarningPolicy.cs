using QuietLog.Core.Models;

namespace QuietLog.Core.Policies;

public static class CaptureWarningPolicy
{
    // Warns about a missing source only when the person chose to record it: a source they turned off
    // in the "Before recording" dialog is expected to be absent.
    public static CaptureWarnings Evaluate(RecordingSession session, RecordingSessionAudio audio,
        int remoteSegmentCount, int microphoneSegmentCount)
    {
        var warnings = CaptureWarnings.None;
        if (session.CaptureSystemAudio && (audio.Remote == null || remoteSegmentCount == 0))
            warnings |= CaptureWarnings.RemoteMissing;
        if (session.CaptureMicrophone && (audio.Microphone == null || microphoneSegmentCount == 0))
            warnings |= CaptureWarnings.MicrophoneMissing;
        if (session.Interrupted || audio.HasUnusableTracks || audio.Remote?.WasRepaired == true ||
            audio.Microphone?.WasRepaired == true)
            warnings |= CaptureWarnings.Interrupted;
        if (remoteSegmentCount == 0 && microphoneSegmentCount == 0)
            warnings |= CaptureWarnings.NoSpeech;
        return warnings;
    }
}
