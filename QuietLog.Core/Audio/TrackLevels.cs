using System;

namespace QuietLog.Core.Audio;

/// <summary>Loudness measures shared by the steps that prepare a recorded track for Whisper.</summary>
internal static class TrackLevels
{
    /// <summary>Tracks are measured in 100 ms frames.</summary>
    public const int FrameSamples = SpeechTrackWriter.TargetSampleRate / 10;

    /// <summary>A frame this loud (about -40 dBFS RMS) can hold speech.</summary>
    public const double SpeechRms = 0.01;

    /// <summary>
    /// Below this level (about -60 dBFS RMS) a frame is silence: the padding the writer inserts,
    /// or an output with nothing playing. Microphone room noise and quiet speech are louder.
    /// </summary>
    public const double SilenceRms = 0.001;

    public static double Rms(ReadOnlySpan<float> samples)
    {
        if (samples.IsEmpty) return 0;
        double sum = 0;
        foreach (var sample in samples) sum += sample * sample;
        return Math.Sqrt(sum / samples.Length);
    }
}
