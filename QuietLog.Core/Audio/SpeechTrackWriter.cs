using System;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace QuietLog.Core.Audio;

/// <summary>
/// Converts captured device audio (PCM or IEEE float, any sample rate, any channel count) into a
/// 16 kHz 16-bit mono WAV while recording, so no multi-gigabyte raw file is ever written and no
/// post-recording resample step is needed.
/// <para>
/// Each buffer is stamped with the session clock. When the device delivered less audio than the
/// clock says has elapsed (a device restart, a stalled loopback stream during silence), the gap is
/// filled with silence so "Me" and "Remote" tracks stay aligned for chronological merging.
/// </para>
/// </summary>
public sealed class SpeechTrackWriter : IDisposable
{
    public const int TargetSampleRate = 16000;

    /// <summary>Gaps shorter than this are normal capture jitter and are not padded.</summary>
    public static readonly TimeSpan MaxClockDrift = TimeSpan.FromMilliseconds(500);

    private static readonly Guid SubtypePcm = new("00000001-0000-0010-8000-00aa00389b71");
    private static readonly Guid SubtypeIeeeFloat = new("00000003-0000-0010-8000-00aa00389b71");
    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(5);

    private readonly object _gate = new();
    private readonly WaveFileWriter _writer;
    private readonly float[] _resampled = new float[8192];
    private byte[] _pcm16 = new byte[16384];
    private float[] _mono = new float[4096];

    private SourceFormat? _source;
    private FloatQueue? _queue;
    private ISampleProvider? _resampler;
    private TimeSpan _lastFlush;
    private float _peak;
    private bool _disposed;

    public SpeechTrackWriter(string path)
    {
        Path = path;
        _writer = new WaveFileWriter(path, new WaveFormat(TargetSampleRate, 16, 1));
    }

    public string Path { get; }

    /// <summary>Number of 16 kHz samples written so far (audio + padding).</summary>
    public long SamplesWritten { get; private set; }

    /// <summary>Number of samples that came from the device (excludes silence padding).</summary>
    public long CapturedSamples { get; private set; }

    /// <summary>Whether a device supplied a sample above a -60 dBFS peak.</summary>
    public bool HasSignal { get; private set; }

    public TimeSpan Duration => TimeSpan.FromSeconds((double)SamplesWritten / TargetSampleRate);

    /// <summary>
    /// Returns the loudest device sample (0 to 1) written since the last call and starts a new
    /// measurement, so the UI can show a live level meter for this track.
    /// </summary>
    public float TakePeakLevel()
    {
        lock (_gate)
        {
            var peak = _peak;
            _peak = 0;
            return peak;
        }
    }

    /// <summary>Sets (or changes, after a device restart) the format of the incoming device audio.</summary>
    public void SetSourceFormat(WaveFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        var source = SourceFormat.From(format);
        lock (_gate)
        {
            ThrowIfDisposed();
            _source = source;
            if (format.SampleRate == TargetSampleRate)
            {
                _queue = null;
                _resampler = null;
            }
            else
            {
                _queue = new FloatQueue(format.SampleRate);
                _resampler = new WdlResamplingSampleProvider(_queue, TargetSampleRate);
            }
        }
    }

    /// <summary>
    /// Appends one device buffer. <paramref name="sessionPositionAtEnd"/> is the session clock
    /// at the moment the buffer arrived, i.e. the time of its last sample.
    /// </summary>
    public void Write(byte[] buffer, int offset, int count, TimeSpan sessionPositionAtEnd)
    {
        lock (_gate)
        {
            if (_disposed || _source is null || count <= 0) return;

            var frames = DecodeToMono(_source, buffer, offset, count);
            if (frames == 0) return;
            for (int i = 0; i < frames; i++)
            {
                if (!float.IsFinite(_mono[i])) _mono[i] = 0;
                _peak = Math.Max(_peak, Math.Abs(_mono[i]));
            }
            HasSignal |= _peak > 0.001f;

            var incoming = (long)Math.Round(frames * (double)TargetSampleRate / _source.SampleRate);
            var expectedEnd = (long)(sessionPositionAtEnd.TotalSeconds * TargetSampleRate);
            var gap = expectedEnd - SamplesWritten - incoming;
            if (gap > MaxClockDrift.TotalSeconds * TargetSampleRate)
            {
                WriteSilenceCore(gap);
            }

            if (_resampler is null)
            {
                WriteFloats(_mono, frames, captured: true);
            }
            else
            {
                _queue!.Enqueue(_mono, frames);
                int read;
                while ((read = _resampler.Read(_resampled, 0, _resampled.Length)) > 0)
                {
                    WriteFloats(_resampled, read, captured: true);
                }
            }

            if (sessionPositionAtEnd - _lastFlush >= FlushInterval)
            {
                // WaveFileWriter.Flush rewrites the RIFF header, so a crash mid-meeting
                // still leaves a playable, transcribable file.
                _writer.Flush();
                _lastFlush = sessionPositionAtEnd;
            }
        }
    }

    /// <summary>Pads silence so the track reaches <paramref name="sessionPosition"/>.</summary>
    public void PadTo(TimeSpan sessionPosition)
    {
        lock (_gate)
        {
            if (_disposed) return;
            var target = (long)(sessionPosition.TotalSeconds * TargetSampleRate);
            if (target > SamplesWritten) WriteSilenceCore(target - SamplesWritten);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _writer.Dispose();
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private int DecodeToMono(SourceFormat source, byte[] buffer, int offset, int count)
    {
        var frames = count / source.BlockAlign;
        if (_mono.Length < frames) _mono = new float[Math.Max(frames, _mono.Length * 2)];

        var channels = source.Channels;
        var bytesPerSample = source.BitsPerSample / 8;
        var span = buffer.AsSpan(offset, frames * source.BlockAlign);

        for (int f = 0; f < frames; f++)
        {
            float sum = 0;
            var frameStart = f * source.BlockAlign;
            for (int c = 0; c < channels; c++)
            {
                var s = span.Slice(frameStart + c * bytesPerSample, bytesPerSample);
                sum += source.IsFloat
                    ? BitConverter.ToSingle(s)
                    : source.BitsPerSample switch
                    {
                        16 => BitConverter.ToInt16(s) / 32768f,
                        24 => ((s[0] | (s[1] << 8) | ((sbyte)s[2] << 16))) / 8388608f,
                        32 => BitConverter.ToInt32(s) / 2147483648f,
                        _ => (s[0] - 128) / 128f // 8-bit unsigned PCM
                    };
            }
            _mono[f] = sum / channels;
        }
        return frames;
    }

    private void WriteFloats(float[] samples, int count, bool captured)
    {
        var bytes = count * 2;
        if (_pcm16.Length < bytes) _pcm16 = new byte[bytes];
        for (int i = 0; i < count; i++)
        {
            var v = (short)Math.Clamp(MathF.Round(samples[i] * 32767f), short.MinValue, short.MaxValue);
            _pcm16[2 * i] = (byte)v;
            _pcm16[2 * i + 1] = (byte)(v >> 8);
        }
        _writer.Write(_pcm16, 0, bytes);
        SamplesWritten += count;
        if (captured) CapturedSamples += count;
    }

    private void WriteSilenceCore(long samples)
    {
        Array.Clear(_resampled);
        while (samples > 0)
        {
            var n = (int)Math.Min(samples, _resampled.Length);
            WriteFloats(_resampled, n, captured: false);
            samples -= n;
        }
    }

    private sealed record SourceFormat(int SampleRate, int Channels, int BitsPerSample, int BlockAlign, bool IsFloat)
    {
        public static SourceFormat From(WaveFormat format)
        {
            bool isFloat;
            if (format is WaveFormatExtensible ext)
            {
                if (ext.SubFormat == SubtypeIeeeFloat) isFloat = true;
                else if (ext.SubFormat == SubtypePcm) isFloat = false;
                else throw new NotSupportedException($"Unsupported capture subformat {ext.SubFormat}.");
            }
            else
            {
                isFloat = format.Encoding switch
                {
                    WaveFormatEncoding.IeeeFloat => true,
                    WaveFormatEncoding.Pcm => false,
                    _ => throw new NotSupportedException($"Unsupported capture encoding {format.Encoding}.")
                };
            }

            if (isFloat && format.BitsPerSample != 32)
                throw new NotSupportedException($"Unsupported float bit depth {format.BitsPerSample}.");
            if (!isFloat && format.BitsPerSample is not (8 or 16 or 24 or 32))
                throw new NotSupportedException($"Unsupported PCM bit depth {format.BitsPerSample}.");
            if (format.Channels < 1)
                throw new NotSupportedException("Capture format has no channels.");

            return new SourceFormat(format.SampleRate, format.Channels, format.BitsPerSample, format.BlockAlign, isFloat);
        }
    }

    /// <summary>Mono float FIFO feeding the streaming resampler.</summary>
    private sealed class FloatQueue : ISampleProvider
    {
        private float[] _buffer = new float[16384];
        private int _start;
        private int _count;

        public FloatQueue(int sampleRate) => WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);

        public WaveFormat WaveFormat { get; }

        public void Enqueue(float[] samples, int count)
        {
            if (_start + _count + count > _buffer.Length)
            {
                if (_count + count > _buffer.Length)
                {
                    var bigger = new float[Math.Max(_buffer.Length * 2, _count + count)];
                    Array.Copy(_buffer, _start, bigger, 0, _count);
                    _buffer = bigger;
                }
                else
                {
                    Array.Copy(_buffer, _start, _buffer, 0, _count);
                }
                _start = 0;
            }
            Array.Copy(samples, 0, _buffer, _start + _count, count);
            _count += count;
        }

        public int Read(float[] buffer, int offset, int count)
        {
            var n = Math.Min(count, _count);
            Array.Copy(_buffer, _start, buffer, offset, n);
            _start += n;
            _count -= n;
            if (_count == 0) _start = 0;
            return n;
        }
    }
}
