using System;
using System.IO;
using NAudio.Wave;
using QuietLog.Core.Audio;
using Xunit;

namespace QuietLog.Tests;

public sealed class SpeechTrackWriterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"quietlog_audio_{Guid.NewGuid():N}");

    public SpeechTrackWriterTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static byte[] FloatSine(int sampleRate, int channels, double seconds, double freq = 440, float amplitude = 0.5f)
    {
        var frames = (int)(sampleRate * seconds);
        var bytes = new byte[frames * channels * 4];
        for (int f = 0; f < frames; f++)
        {
            var v = (float)(amplitude * Math.Sin(2 * Math.PI * freq * f / sampleRate));
            for (int c = 0; c < channels; c++)
                BitConverter.TryWriteBytes(bytes.AsSpan((f * channels + c) * 4, 4), v);
        }
        return bytes;
    }

    private static byte[] Pcm16Sine(int sampleRate, double seconds, double freq = 440)
    {
        var frames = (int)(sampleRate * seconds);
        var bytes = new byte[frames * 2];
        for (int f = 0; f < frames; f++)
        {
            var v = (short)(16000 * Math.Sin(2 * Math.PI * freq * f / sampleRate));
            BitConverter.TryWriteBytes(bytes.AsSpan(f * 2, 2), v);
        }
        return bytes;
    }

    /// <summary>Feeds the buffer in 10 ms device-sized chunks, stamping each with a real-time session clock.</summary>
    private static void FeedRealtime(SpeechTrackWriter writer, byte[] data, WaveFormat format, TimeSpan startAt)
    {
        var chunk = format.AverageBytesPerSecond / 100;
        chunk -= chunk % format.BlockAlign;
        for (int offset = 0; offset < data.Length; offset += chunk)
        {
            var n = Math.Min(chunk, data.Length - offset);
            var endPos = startAt + TimeSpan.FromSeconds((offset + n) / (double)format.AverageBytesPerSecond);
            writer.Write(data, offset, n, endPos);
        }
    }

    private static (WaveFormat Format, long Samples, float Peak) ReadBack(string path)
    {
        using var reader = new WaveFileReader(path);
        var samples = reader.SampleCount;
        float peak = 0;
        var buf = new byte[4096];
        int read;
        while ((read = reader.Read(buf, 0, buf.Length)) > 0)
        {
            for (int i = 0; i + 1 < read; i += 2)
                peak = Math.Max(peak, Math.Abs(BitConverter.ToInt16(buf, i) / 32768f));
        }
        return (reader.WaveFormat, samples, peak);
    }

    [Theory]
    [InlineData(48000, 2)]   // typical shared-mode loopback mix format
    [InlineData(44100, 2)]
    [InlineData(48000, 8)]   // 7.1 virtual-surround headset
    [InlineData(16000, 1)]   // already at target rate (no resampler)
    public void Write_FloatInput_Produces16kMonoOfSameDuration(int rate, int channels)
    {
        var path = Path.Combine(_dir, $"f_{rate}_{channels}.wav");
        var format = WaveFormat.CreateIeeeFloatWaveFormat(rate, channels);
        using (var writer = new SpeechTrackWriter(path))
        {
            writer.SetSourceFormat(format);
            FeedRealtime(writer, FloatSine(rate, channels, 2.0), format, TimeSpan.Zero);
        }

        var (outFormat, samples, peak) = ReadBack(path);
        Assert.Equal(16000, outFormat.SampleRate);
        Assert.Equal(1, outFormat.Channels);
        Assert.Equal(16, outFormat.BitsPerSample);
        Assert.InRange(samples, 32000 - 400, 32000 + 50);
        Assert.InRange(peak, 0.4f, 0.6f); // averaging identical channels keeps the level
    }

    [Fact]
    public void Write_ExtensibleFloatFormatFromWasapi_IsDecodedAsFloat()
    {
        var path = Path.Combine(_dir, "ext.wav");
        var format = new WaveFormatExtensible(48000, 32, 2); // 32-bit => IEEE float subformat
        using (var writer = new SpeechTrackWriter(path))
        {
            writer.SetSourceFormat(format);
            FeedRealtime(writer, FloatSine(48000, 2, 1.0), format, TimeSpan.Zero);
        }

        var (_, samples, peak) = ReadBack(path);
        Assert.InRange(samples, 16000 - 400, 16000 + 50);
        Assert.InRange(peak, 0.4f, 0.6f);
    }

    [Fact]
    public void Write_Pcm16Input_IsResampled()
    {
        var path = Path.Combine(_dir, "pcm.wav");
        var format = new WaveFormat(44100, 16, 1);
        using (var writer = new SpeechTrackWriter(path))
        {
            writer.SetSourceFormat(format);
            FeedRealtime(writer, Pcm16Sine(44100, 1.0), format, TimeSpan.Zero);
        }

        var (_, samples, peak) = ReadBack(path);
        Assert.InRange(samples, 16000 - 400, 16000 + 50);
        Assert.InRange(peak, 0.4f, 0.6f);
    }

    [Fact]
    public void Write_AfterDeviceGap_PadsSilenceToKeepTimelineAligned()
    {
        var path = Path.Combine(_dir, "gap.wav");
        var format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        using (var writer = new SpeechTrackWriter(path))
        {
            writer.SetSourceFormat(format);
            FeedRealtime(writer, FloatSine(48000, 2, 1.0), format, TimeSpan.Zero);

            // Device disappears for 2 s, comes back with a different format (e.g. Bluetooth hands-free)
            var newFormat = WaveFormat.CreateIeeeFloatWaveFormat(16000, 1);
            writer.SetSourceFormat(newFormat);
            FeedRealtime(writer, FloatSine(16000, 1, 1.0), newFormat, TimeSpan.FromSeconds(3));

            Assert.True(writer.CapturedSamples < writer.SamplesWritten);
        }

        var (_, samples, _) = ReadBack(path);
        Assert.InRange(samples, 4 * 16000 - 600, 4 * 16000 + 100); // 1 s audio + 2 s silence + 1 s audio
    }

    [Fact]
    public void Write_SmallJitter_IsNotPadded()
    {
        var path = Path.Combine(_dir, "jitter.wav");
        var format = WaveFormat.CreateIeeeFloatWaveFormat(16000, 1);
        using var writer = new SpeechTrackWriter(path);
        writer.SetSourceFormat(format);
        var data = FloatSine(16000, 1, 1.0);
        // Buffer arrives 200 ms "late" relative to its content: normal latency, no padding expected.
        writer.Write(data, 0, data.Length, TimeSpan.FromSeconds(1.2));
        Assert.Equal(writer.CapturedSamples, writer.SamplesWritten);
    }

    [Fact]
    public void Write_ClipsOverRangeFloatInsteadOfWrappingAround()
    {
        var path = Path.Combine(_dir, "clip.wav");
        var format = WaveFormat.CreateIeeeFloatWaveFormat(16000, 1);
        using (var writer = new SpeechTrackWriter(path))
        {
            writer.SetSourceFormat(format);
            var data = FloatSine(16000, 1, 0.5, amplitude: 1.8f);
            writer.Write(data, 0, data.Length, TimeSpan.FromSeconds(0.5));
        }

        using var reader = new WaveFileReader(path);
        var buf = new byte[reader.Length];
        reader.ReadExactly(buf, 0, buf.Length);
        // A wrapped sample would flip sign mid-peak; clamped samples sit at the rails.
        short max = short.MinValue, min = short.MaxValue;
        for (int i = 0; i < buf.Length; i += 2)
        {
            var v = BitConverter.ToInt16(buf, i);
            max = Math.Max(max, v);
            min = Math.Min(min, v);
        }
        Assert.Equal(short.MaxValue, max);
        Assert.True(min <= short.MinValue + 1);
    }

    [Fact]
    public void Flush_KeepsFileReadableBeforeDispose()
    {
        var path = Path.Combine(_dir, "crash.wav");
        var format = WaveFormat.CreateIeeeFloatWaveFormat(16000, 1);
        var writer = new SpeechTrackWriter(path);
        writer.SetSourceFormat(format);
        FeedRealtime(writer, FloatSine(16000, 1, 6.0), format, TimeSpan.Zero);

        // Simulate a crash: copy the file while the writer is still open.
        var copy = Path.Combine(_dir, "crash_copy.wav");
        using (var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var dst = File.Create(copy))
            src.CopyTo(dst);
        writer.Dispose();

        var (_, samples, _) = ReadBack(copy);
        Assert.True(samples >= 5 * 16000, $"Expected header flushed for at least 5 s, got {samples} samples");
    }

    [Fact]
    public void TakePeakLevel_ReportsLoudestDeviceSampleThenResets()
    {
        var format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        using var writer = new SpeechTrackWriter(Path.Combine(_dir, "peak.wav"));
        writer.SetSourceFormat(format);
        Assert.Equal(0f, writer.TakePeakLevel());

        FeedRealtime(writer, FloatSine(48000, 2, 0.5, amplitude: 0.5f), format, TimeSpan.Zero);
        Assert.InRange(writer.TakePeakLevel(), 0.49f, 0.51f);
        Assert.Equal(0f, writer.TakePeakLevel());

        // Silence padding for a stalled device is not device audio, so it must not move the meter.
        writer.PadTo(TimeSpan.FromSeconds(3));
        Assert.Equal(0f, writer.TakePeakLevel());
    }
}
