using System;

namespace QuietLog.Core.Audio;

/// <summary>
/// Picks the stretch of a track that spoken-language detection should listen to.
/// <para>
/// Whisper detects the language once, from the first 30 seconds it is given. A track can start with
/// background noise or with the short silence <see cref="CondensedTrack"/> keeps before the first
/// sound; detecting on that picks an arbitrary language for the whole track, so detection starts
/// where the track first gets loud enough to hold speech.
/// </para>
/// </summary>
public static class LanguageDetectionWindow
{
    public static readonly TimeSpan Length = TimeSpan.FromSeconds(30);

    private const int PreRollSamples = SpeechTrackWriter.TargetSampleRate / 4;

    /// <summary>
    /// Returns up to 30 seconds of the given 16 kHz mono samples, starting just before the first
    /// 100 ms frame loud enough to hold speech, or before the loudest frame when the samples are
    /// quiet throughout. Returns null when the samples are silent.
    /// </summary>
    public static float[]? Select(float[] samples)
    {
        int? speechStart = null;
        int loudestStart = 0;
        double loudestRms = 0;
        for (int start = 0; start < samples.Length; start += TrackLevels.FrameSamples)
        {
            var rms = TrackLevels.Rms(samples.AsSpan(start, Math.Min(TrackLevels.FrameSamples, samples.Length - start)));
            if (rms >= TrackLevels.SpeechRms)
            {
                speechStart = start;
                break;
            }
            if (rms > loudestRms)
            {
                loudestRms = rms;
                loudestStart = start;
            }
        }

        var windowStart = speechStart ?? (loudestRms >= TrackLevels.SilenceRms ? loudestStart : -1);
        if (windowStart < 0) return null;

        windowStart = Math.Max(0, windowStart - PreRollSamples);
        var length = Math.Min((int)(Length.TotalSeconds * SpeechTrackWriter.TargetSampleRate), samples.Length - windowStart);
        return samples.AsSpan(windowStart, length).ToArray();
    }
}
