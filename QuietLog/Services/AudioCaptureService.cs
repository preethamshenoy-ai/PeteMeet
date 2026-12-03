using System.Diagnostics;
using NAudio.Wave;
using NAudio.CoreAudioApi;
using QuietLog.Core.Audio;

namespace QuietLog.Services;

public sealed class AudioCaptureService : IDisposable
{
    private WasapiLoopbackCapture? _loopback;
    private WasapiCapture? _mic;
    private SpeechTrackWriter? _remote;
    private SpeechTrackWriter? _local;
    private readonly Stopwatch _clock = new();
    private readonly object _gate = new();
    private volatile bool _stopping;

    public bool IsRecording { get; private set; }
    public event Action? CaptureInterrupted;

    public void StartSession(string sessionDir)
    {
        Directory.CreateDirectory(sessionDir);
        _stopping = false;
        try
        {
            _loopback = new WasapiLoopbackCapture();
            _mic = new WasapiCapture();
            _remote = new SpeechTrackWriter(Path.Combine(sessionDir, "remote_16k.wav"));
            _local = new SpeechTrackWriter(Path.Combine(sessionDir, "me_16k.wav"));
            Connect(_loopback, _remote);
            Connect(_mic, _local);
            _clock.Restart();
            _loopback.StartRecording();
            _mic.StartRecording();
            IsRecording = true;
        }
        catch
        {
            Dispose();
            // The folder is new for this session and holds only the empty track files.
            try { Directory.Delete(sessionDir, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    private void Connect(WasapiCapture capture, SpeechTrackWriter writer)
    {
        writer.SetSourceFormat(capture.WaveFormat);
        capture.DataAvailable += (_, e) =>
        {
            lock (_gate)
            {
                if (!_stopping)
                    writer.Write(e.Buffer, 0, e.BytesRecorded, _clock.Elapsed);
            }
        };
        capture.RecordingStopped += (_, _) =>
        {
            if (!_stopping) CaptureInterrupted?.Invoke();
        };
    }

    /// <summary>
    /// Loudest sample (0 to 1) on each track since the last call. Remote stays at 0 while nothing
    /// plays through the speakers, because Windows sends no loopback audio during silence.
    /// </summary>
    public (float Me, float Remote) TakeLevels()
    {
        lock (_gate)
        {
            return (_local?.TakePeakLevel() ?? 0f, _remote?.TakePeakLevel() ?? 0f);
        }
    }

    public (string? Remote16k, string? Me16k) StopAndResample(string sessionDir)
    {
        string? remote;
        string? local;
        lock (_gate)
        {
            _stopping = true;
            remote = _remote?.CapturedSamples > 0 ? _remote.Path : null;
            local = _local?.CapturedSamples > 0 ? _local.Path : null;
        }
        Dispose();
        foreach (var (path, track) in new[] { (remote, "remote"), (local, "me") })
        {
            if (path != null) continue;
            try { File.Delete(Path.Combine(sessionDir, track + "_16k.wav")); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return (remote, local);
    }

    public void Dispose()
    {
        _stopping = true;
        IsRecording = false;
        _loopback?.Dispose();
        _mic?.Dispose();
        _loopback = null;
        _mic = null;
        lock (_gate)
        {
            _remote?.Dispose();
            _local?.Dispose();
            _remote = null;
            _local = null;
        }
        _clock.Stop();
    }
}
