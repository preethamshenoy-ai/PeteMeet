using System;
using System.Collections.Generic;
using NAudio.Wave;

namespace QuietLog.Core.Audio;

/// <summary>
/// A recorded track with its long silences shortened, ready for Whisper, plus the map back to
/// positions in the original track.
/// <para>
/// Whisper handles long digital silence badly: with 30 s or more of it before speech it can drop the
/// speech entirely, after a long gap it stamps later lines too early, and it invents text ("You", or
/// a repeated sentence) inside the silence. The system-audio track has such silences whenever nothing
/// plays, because <see cref="SpeechTrackWriter"/> pads them to keep the tracks aligned. Here silence
/// before the first sound and after the last is cut to <see cref="KeptSilence"/>, any silence between
/// sounds longer than twice that is cut to <see cref="KeptSilence"/> on each side, and transcript
/// times are mapped back with <see cref="ToTrackSpan"/>.
/// </para>
/// </summary>
public sealed class CondensedTrack
{
    /// <summary>
    /// Silence kept beside each cut. With less, Whisper tends to drop the last word before a cut.
    /// </summary>
    public static readonly TimeSpan KeptSilence = TimeSpan.FromSeconds(1);

    private const int Rate = SpeechTrackWriter.TargetSampleRate;
    private const int KeptSilenceFrames = 10;
    private const long KeptSilenceSamples = KeptSilenceFrames * TrackLevels.FrameSamples;

    /// <summary>A transcript line belongs to each stretch of sound between cuts that holds this much of it.</summary>
    private const double MinimumOverlapSamples = Rate;

    private readonly Piece[] _pieces;

    private CondensedTrack(float[] samples, Piece[] pieces)
    {
        Samples = samples;
        _pieces = pieces;
    }

    /// <summary>16 kHz mono samples of the track with long silences shortened.</summary>
    public float[] Samples { get; }

    /// <summary>
    /// Reads a 16 kHz 16-bit mono track. Returns null when the track holds nothing louder than
    /// silence, so there is nothing to transcribe.
    /// </summary>
    public static CondensedTrack? Read(string wavPath)
    {
        using var reader = new WaveFileReader(wavPath);
        var format = reader.WaveFormat;
        if (format.Encoding != WaveFormatEncoding.Pcm || format.BitsPerSample != 16 ||
            format.Channels != 1 || format.SampleRate != Rate)
            throw new InvalidDataException("The recorded track is not 16 kHz 16-bit mono audio.");

        // First pass: measure each frame. Second pass: read only what is kept, so memory stays
        // within the size of the condensed audio however long the silences were.
        var levels = new List<double>();
        var frame = new float[TrackLevels.FrameSamples];
        var provider = reader.ToSampleProvider();
        long totalSamples = 0;
        int read;
        while ((read = ReadFully(provider, frame, 0, frame.Length)) > 0)
        {
            levels.Add(TrackLevels.Rms(frame.AsSpan(0, read)));
            totalSamples += read;
        }

        var ranges = KeptRanges(levels, totalSamples);
        if (ranges.Count == 0) return null;

        long condensedLength = 0;
        foreach (var range in ranges) condensedLength += range.Length;
        var samples = new float[checked((int)condensedLength)];
        var pieces = new Piece[ranges.Count];
        long condensedStart = 0;
        for (int i = 0; i < ranges.Count; i++)
        {
            var range = ranges[i];
            reader.Position = range.Start * format.BlockAlign;
            var got = ReadFully(reader.ToSampleProvider(), samples, (int)condensedStart, (int)range.Length);
            if (got != range.Length) throw new InvalidDataException("The recorded track ended early.");
            pieces[i] = new Piece(range.Start, condensedStart, range.Length,
                SoundStart: condensedStart + (range.CutBefore ? KeptSilenceSamples : 0),
                SoundEnd: condensedStart + range.Length - (range.CutAfter ? KeptSilenceSamples : 0));
            condensedStart += range.Length;
        }

        return new CondensedTrack(samples, pieces);
    }

    /// <summary>
    /// Converts the start and end of a transcript line in <see cref="Samples"/> to times in the
    /// original track.
    /// <para>
    /// Whisper often starts a line where the previous line ended, so the first line after a cut can
    /// start in the last moments of sound before it, and the first line of a track starts in the
    /// silence kept before its sound. A line is therefore placed across the stretches of sound between
    /// cuts that hold at least a second of it (or, failing that, in the one that holds the most of it),
    /// and its start and end are moved out of the silence kept beside the cuts.
    /// </para>
    /// </summary>
    public (TimeSpan Start, TimeSpan End) ToTrackSpan(TimeSpan start, TimeSpan end)
    {
        var startPosition = Math.Max(0, start.TotalSeconds * Rate);
        var endPosition = Math.Max(startPosition, end.TotalSeconds * Rate);

        int first = -1, last = -1, largest = 0;
        var largestOverlap = double.NegativeInfinity;
        for (int i = 0; i < _pieces.Length; i++)
        {
            var overlap = Math.Min(endPosition, _pieces[i].SoundEnd) - Math.Max(startPosition, _pieces[i].SoundStart);
            if (overlap > largestOverlap)
            {
                largestOverlap = overlap;
                largest = i;
            }
            if (overlap < MinimumOverlapSamples) continue;
            if (first < 0) first = i;
            last = i;
        }
        if (first < 0) first = last = largest;

        // The silence kept beside a cut holds no sound, so no line starts or ends inside it.
        var startPiece = _pieces[first];
        var endPiece = _pieces[last];
        startPosition = Math.Max(startPosition, startPiece.SoundStart);
        endPosition = Math.Min(endPosition, endPiece.SoundEnd);

        var trackStart = startPiece.ToTrackSeconds(startPosition);
        var trackEnd = endPiece.ToTrackSeconds(endPosition);
        return (TimeSpan.FromSeconds(trackStart), TimeSpan.FromSeconds(Math.Max(trackStart, trackEnd)));
    }

    /// <summary>
    /// Returns the sample ranges of the track to keep, given the RMS level of each 100 ms frame, and
    /// whether silence was cut just before and just after each.
    /// </summary>
    private static List<KeptRange> KeptRanges(IReadOnlyList<double> frameLevels, long totalSamples)
    {
        var frames = frameLevels.Count;
        var removed = new List<(int Start, int End)>();
        int frameIndex = 0;
        while (frameIndex < frames)
        {
            if (frameLevels[frameIndex] >= TrackLevels.SilenceRms)
            {
                frameIndex++;
                continue;
            }

            var runStart = frameIndex;
            while (frameIndex < frames && frameLevels[frameIndex] < TrackLevels.SilenceRms) frameIndex++;
            var runEnd = frameIndex;
            if (runStart == 0 && runEnd == frames) return [];

            var cutStart = runStart == 0 ? 0 : runStart + KeptSilenceFrames;
            var cutEnd = runEnd == frames ? frames : runEnd - KeptSilenceFrames;
            if (cutEnd > cutStart) removed.Add((cutStart, cutEnd));
        }

        var kept = new List<KeptRange>();
        long next = 0;
        var cutBefore = false;
        foreach (var (start, end) in removed)
        {
            var cutStartSample = Math.Min((long)start * TrackLevels.FrameSamples, totalSamples);
            if (cutStartSample > next) kept.Add(new KeptRange(next, cutStartSample - next, cutBefore, CutAfter: true));
            next = Math.Min((long)end * TrackLevels.FrameSamples, totalSamples);
            cutBefore = true;
        }
        if (totalSamples > next) kept.Add(new KeptRange(next, totalSamples - next, cutBefore, CutAfter: false));
        return kept;
    }

    private static int ReadFully(ISampleProvider provider, float[] buffer, int offset, int count)
    {
        int total = 0, read;
        while (total < count && (read = provider.Read(buffer, offset + total, count - total)) > 0)
            total += read;
        return total;
    }

    private readonly record struct KeptRange(long Start, long Length, bool CutBefore, bool CutAfter);

    /// <summary>
    /// A kept stretch of the track, placed at <paramref name="CondensedStart"/> in the condensed
    /// samples; its sound runs from <paramref name="SoundStart"/> to <paramref name="SoundEnd"/>,
    /// between the silence kept beside each cut.
    /// </summary>
    private readonly record struct Piece(long TrackStart, long CondensedStart, long Length, long SoundStart, long SoundEnd)
    {
        public double ToTrackSeconds(double condensedPosition) =>
            (TrackStart + Math.Clamp(condensedPosition - CondensedStart, 0, Length)) / Rate;
    }
}
