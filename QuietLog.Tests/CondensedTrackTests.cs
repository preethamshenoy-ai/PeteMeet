using System;
using System.IO;
using System.Linq;
using NAudio.Wave;
using QuietLog.Core.Audio;
using Xunit;

namespace QuietLog.Tests;

public sealed class CondensedTrackTests : IDisposable
{
    private const int Rate = SpeechTrackWriter.TargetSampleRate;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"quietlog_condense_{Guid.NewGuid():N}");

    public CondensedTrackTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    [Fact]
    public void Read_CutsSilencePaddedBeforeALateTrack()
    {
        // System audio that starts 40 s into the recording: the writer pads 40 s of silence first.
        var path = Path.Combine(_dir, "remote.wav");
        using (var writer = new SpeechTrackWriter(path))
        {
            writer.SetSourceFormat(new WaveFormat(Rate, 16, 1));
            var speech = Pcm16(Tone(2, 0.5f));
            writer.Write(speech, 0, speech.Length, TimeSpan.FromSeconds(42));
        }

        var track = CondensedTrack.Read(path);

        Assert.NotNull(track);
        Assert.Equal(Rate * 3, track.Samples.Length); // 1 s of the padding, then the 2 s of sound
        Assert.All(track.Samples[..Rate], sample => Assert.Equal(0f, sample));
        Assert.True(track.Samples[Rate..(Rate * 11 / 10)].Max(Math.Abs) > 0.3f);
        // Whisper starts the first line at 0 s, in the kept silence; the line starts with the sound.
        Assert.Equal(Span(40, 42), track.ToTrackSpan(Seconds(0), Seconds(3)));
        Assert.Equal(Span(40, 41.5), track.ToTrackSpan(Seconds(1), Seconds(2.5)));
    }

    [Fact]
    public void Read_ShortensALongGapAndMapsLaterLinesPastIt()
    {
        var samples = Tone(2, 0.5f).Concat(new float[Rate * 40]).Concat(Tone(2, 0.4f)).ToArray();

        var track = CondensedTrack.Read(WriteWav("gap.wav", samples));

        Assert.NotNull(track);
        Assert.Equal(Rate * 6, track.Samples.Length); // 2 s, 1 s + 1 s of the gap, 2 s
        var secondSound = track.Samples[(Rate * 4)..];
        Assert.Equal(Rate * 2, secondSound.Length);
        Assert.True(samples[(Rate * 42)..].Zip(secondSound).Max(pair => Math.Abs(pair.First - pair.Second)) < 0.0001f);
        Assert.Equal(Span(0.5, 1.5), track.ToTrackSpan(Seconds(0.5), Seconds(1.5)));
        Assert.Equal(Span(42, 43.5), track.ToTrackSpan(Seconds(4), Seconds(5.5)));
    }

    [Fact]
    public void ToTrackSpan_PlacesLinesThatCrossACutWhereTheirSoundIs()
    {
        // Sound at 0-2 s and 42-44 s of the track; 2-4 s and 4-6 s of the condensed samples.
        var samples = Tone(2, 0.5f).Concat(new float[Rate * 40]).Concat(Tone(2, 0.4f)).ToArray();
        var track = CondensedTrack.Read(WriteWav("gap.wav", samples));
        Assert.NotNull(track);

        // Whisper starts the line after the gap where the line before it ended, 0.2 s before the cut.
        Assert.Equal(Span(42, 43.5), track.ToTrackSpan(Seconds(1.8), Seconds(5.5)));
        // A short line after the gap whose start drifted back across the cut.
        Assert.Equal(Span(42, 42.5), track.ToTrackSpan(Seconds(1.9), Seconds(4.5)));
        // A line whose end runs just past the cut.
        Assert.Equal(Span(0.5, 2), track.ToTrackSpan(Seconds(0.5), Seconds(4.2)));
        // A line that holds a second or more on both sides spans the gap.
        Assert.Equal(Span(0.5, 43.5), track.ToTrackSpan(Seconds(0.5), Seconds(5.5)));
        // Times past the end stop at the end of the track.
        Assert.Equal(Span(43.5, 44), track.ToTrackSpan(Seconds(5.5), Seconds(9)));
    }

    [Theory]
    [InlineData(1.5, 5.5)] // two seconds or less: kept whole
    [InlineData(2.0, 6.0)]
    [InlineData(2.5, 6.0)] // longer: one second kept on each side
    [InlineData(90, 6.0)]
    public void Read_CutsOnlyGapsLongerThanTwoSeconds(double gapSeconds, double expectedSeconds)
    {
        var samples = Tone(2, 0.5f).Concat(new float[(int)(Rate * gapSeconds)]).Concat(Tone(2, 0.4f)).ToArray();

        var track = CondensedTrack.Read(WriteWav("gap.wav", samples));

        Assert.NotNull(track);
        Assert.Equal((int)(Rate * expectedSeconds), track.Samples.Length);
        Assert.Equal(Span(gapSeconds + 2.5, gapSeconds + 3.5),
            track.ToTrackSpan(Seconds(expectedSeconds - 1.5), Seconds(expectedSeconds - 0.5)));
    }

    [Fact]
    public void Read_CutsTrailingSilenceIncludingAPartialFrame()
    {
        var samples = Tone(2, 0.5f).Concat(new float[Rate * 3 + 480]).ToArray();

        var track = CondensedTrack.Read(WriteWav("trailing.wav", samples));

        Assert.NotNull(track);
        Assert.Equal(Rate * 3, track.Samples.Length);
        // A line that runs into the kept silence ends with the sound.
        Assert.Equal(Span(0, 2), track.ToTrackSpan(Seconds(0), Seconds(3)));
    }

    [Fact]
    public void Read_KeepsQuietRoomNoise()
    {
        // A microphone in a quiet room sits above the -60 dBFS silence level, so nothing is cut.
        var samples = Tone(2, 0.5f).Concat(Tone(10, 0.003f)).Concat(Tone(2, 0.4f)).ToArray();

        var track = CondensedTrack.Read(WriteWav("room.wav", samples));

        Assert.NotNull(track);
        Assert.Equal(samples.Length, track.Samples.Length);
        Assert.Equal(Span(12, 13), track.ToTrackSpan(Seconds(12), Seconds(13)));
    }

    [Fact]
    public void Read_ReturnsNullWhenThereIsNothingToTranscribe()
    {
        var silent = Path.Combine(_dir, "silent.wav");
        using (var writer = new SpeechTrackWriter(silent))
            writer.PadTo(TimeSpan.FromSeconds(5));

        Assert.Null(CondensedTrack.Read(silent));
        Assert.Null(CondensedTrack.Read(WriteWav("empty.wav", [])));
    }

    [Fact]
    public void Read_RejectsAudioThatIsNot16kMono()
    {
        var path = Path.Combine(_dir, "cd.wav");
        using (var writer = new WaveFileWriter(path, new WaveFormat(44100, 16, 2)))
        {
            var bytes = new byte[44100 * 4];
            writer.Write(bytes, 0, bytes.Length);
        }

        Assert.Throws<InvalidDataException>(() => CondensedTrack.Read(path));
    }

    private static TimeSpan Seconds(double seconds) => TimeSpan.FromSeconds(seconds);

    private static (TimeSpan, TimeSpan) Span(double start, double end) => (Seconds(start), Seconds(end));

    private string WriteWav(string name, float[] samples)
    {
        var path = Path.Combine(_dir, name);
        using var writer = new WaveFileWriter(path, new WaveFormat(Rate, 16, 1));
        var bytes = Pcm16(samples);
        writer.Write(bytes, 0, bytes.Length);
        return path;
    }

    private static float[] Tone(double seconds, float amplitude) =>
        Enumerable.Range(0, (int)(Rate * seconds))
            .Select(i => (float)(amplitude * Math.Sin(2 * Math.PI * 440 * i / Rate)))
            .ToArray();

    private static byte[] Pcm16(float[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
            BitConverter.TryWriteBytes(bytes.AsSpan(i * 2, 2), (short)Math.Round(samples[i] * 32767));
        return bytes;
    }
}
