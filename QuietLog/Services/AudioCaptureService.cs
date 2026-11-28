using System;
using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace QuietLog.Services;

/// <summary>
/// Dual-channel WASAPI Loopback ("Remote") + Microphone ("Me") capture.
/// Runs a silent WasapiOut clock keepalive so WasapiLoopbackCapture never stalls or drifts
/// during silent periods on a call.
/// </summary>
public sealed class AudioCaptureService : IDisposable
{
    private WasapiLoopbackCapture? _loopback;
    private WasapiCapture? _mic;
    private WasapiOut? _silenceClock;
    private WaveFileWriter? _remoteWriter;
    private WaveFileWriter? _meWriter;
    private readonly object _writeLock = new();

    public bool IsRecording { get; private set; }
    public string? RemoteRawPath { get; private set; }
    public string? MeRawPath { get; private set; }

    public void StartSession(string sessionDir)
    {
        if (IsRecording) return;
        Directory.CreateDirectory(sessionDir);

        RemoteRawPath = Path.Combine(sessionDir, "remote_raw.wav");
        MeRawPath = Path.Combine(sessionDir, "me_raw.wav");

        try
        {
            // Keep WASAPI audio engine continuously clocked during call silence
            try
            {
                _silenceClock = new WasapiOut();
                _silenceClock.Init(new SilenceProvider(new WaveFormat(48000, 16, 2)));
                _silenceClock.Play();
            }
            catch
            {
                _silenceClock?.Dispose();
                _silenceClock = null;
            }

            _loopback = new WasapiLoopbackCapture();
            _remoteWriter = new WaveFileWriter(RemoteRawPath, _loopback.WaveFormat);
            _loopback.DataAvailable += (_, e) =>
            {
                lock (_writeLock)
                {
                    if (e.BytesRecorded > 0) _remoteWriter?.Write(e.Buffer, 0, e.BytesRecorded);
                }
            };

            try
            {
                _mic = new WasapiCapture();
                _meWriter = new WaveFileWriter(MeRawPath, _mic.WaveFormat);
                _mic.DataAvailable += (_, e) =>
                {
                    lock (_writeLock)
                    {
                        if (e.BytesRecorded > 0) _meWriter?.Write(e.Buffer, 0, e.BytesRecorded);
                    }
                };
                _mic.StartRecording();
            }
            catch
            {
                _meWriter?.Dispose();
                _mic?.Dispose();
                _meWriter = null;
                _mic = null;
                MeRawPath = null;
            }

            _loopback.StartRecording();
            IsRecording = true;
        }
        catch
        {
            DisposeInternal();
            RemoteRawPath = null;
            MeRawPath = null;
            throw;
        }
    }

    public (string? Remote16k, string? Me16k) StopAndResample(string sessionDir)
    {
        if (!IsRecording) return (null, null);

        _loopback?.StopRecording();
        _mic?.StopRecording();
        _silenceClock?.Stop();
        DisposeInternal();
        IsRecording = false;

        var remote16k = ConvertTo16kMono(RemoteRawPath, Path.Combine(sessionDir, "remote_16k.wav"));
        var me16k = ConvertTo16kMono(MeRawPath, Path.Combine(sessionDir, "me_16k.wav"));

        TryDelete(RemoteRawPath);
        TryDelete(MeRawPath);

        return (remote16k, me16k);
    }

    private static string? ConvertTo16kMono(string? src, string dst)
    {
        if (string.IsNullOrEmpty(src) || !File.Exists(src) || new FileInfo(src).Length <= 44) return null;
        using var reader = new AudioFileReader(src);
        var targetFormat = new WaveFormat(16000, 16, 1);
        using var resampler = new MediaFoundationResampler(reader, targetFormat) { ResamplerQuality = 60 };
        WaveFileWriter.CreateWaveFile(dst, resampler);
        return dst;
    }

    private static void TryDelete(string? path)
    {
        try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
    }

    private void DisposeInternal()
    {
        lock (_writeLock)
        {
            _remoteWriter?.Dispose();
            _meWriter?.Dispose();
            _remoteWriter = null;
            _meWriter = null;
        }
        _loopback?.Dispose();
        _mic?.Dispose();
        _silenceClock?.Dispose();
        _loopback = null;
        _mic = null;
        _silenceClock = null;
    }

    public void Dispose() => DisposeInternal();
}
