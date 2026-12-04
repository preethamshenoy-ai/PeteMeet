using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using QuietLog.Core.Audio;
using QuietLog.Core.Services;

namespace QuietLog.Services;

public sealed record CaptureEndpoint(string Id, string Name);
public sealed record CaptureDevices(CaptureEndpoint? Output, CaptureEndpoint? Microphone);
public sealed record CaptureOutcome(
    TimeSpan Duration,
    bool RemoteReceivedAudio,
    bool MicrophoneReceivedAudio,
    IReadOnlyList<Exception> Errors)
{
    public bool HadError => Errors.Count != 0;
}

public sealed class AudioCaptureService : IDisposable
{
    private WasapiCapture? _loopback;
    private WasapiCapture? _microphone;
    private SpeechTrackWriter? _remote;
    private SpeechTrackWriter? _local;
    private readonly Stopwatch _clock = new();
    private readonly object _gate = new();
    private readonly object _lifecycle = new();
    private readonly List<Exception> _captureErrors = new();
    private bool _stopping;
    private bool _interrupted;

    public bool IsRecording { get; private set; }
    public TimeSpan Elapsed => _clock.Elapsed;
    public event Action? CaptureInterrupted;

    public (IReadOnlyList<CaptureEndpoint> Outputs, IReadOnlyList<CaptureEndpoint> Microphones) GetAvailableDevices()
    {
        using var devices = new MMDeviceEnumerator();
        return (ListDevices(devices, DataFlow.Render, Role.Multimedia),
            ListDevices(devices, DataFlow.Capture, Role.Console));
    }

    private static IReadOnlyList<CaptureEndpoint> ListDevices(MMDeviceEnumerator enumerator, DataFlow flow, Role defaultRole)
    {
        var defaultId = GetDefault(enumerator, flow, defaultRole)?.Id;
        var endpoints = new List<CaptureEndpoint>();
        foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            using (device)
                endpoints.Add(new CaptureEndpoint(device.ID, device.FriendlyName));
        }
        return endpoints.OrderByDescending(endpoint => endpoint.Id == defaultId)
            .ThenBy(endpoint => endpoint.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private static CaptureEndpoint? GetDefault(MMDeviceEnumerator devices, DataFlow flow, Role role)
    {
        if (!devices.HasDefaultAudioEndpoint(flow, role)) return null;
        using var device = devices.GetDefaultAudioEndpoint(flow, role);
        return new CaptureEndpoint(device.ID, device.FriendlyName);
    }

    public void StartSession(string sessionDir, CaptureDevices devices, bool captureMicrophone = true)
    {
        lock (_lifecycle)
        {
            if (IsRecording) throw new InvalidOperationException("A recording is already in progress.");
            if (devices.Output == null && (!captureMicrophone || devices.Microphone == null))
                throw new InvalidOperationException("No audio device is available for recording.");

            Directory.CreateDirectory(sessionDir);
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                if (devices.Output is CaptureEndpoint output)
                {
                    using var device = enumerator.GetDevice(output.Id);
                    _loopback = new WasapiLoopbackCapture(device);
                    _remote = new SpeechTrackWriter(Path.Combine(sessionDir, RecordingSessionRepository.RemoteFilename));
                    Connect(_loopback, _remote);
                }
                if (captureMicrophone && devices.Microphone is CaptureEndpoint microphone)
                {
                    using var device = enumerator.GetDevice(microphone.Id);
                    _microphone = new WasapiCapture(device);
                    _local = new SpeechTrackWriter(Path.Combine(sessionDir, RecordingSessionRepository.MicrophoneFilename));
                    Connect(_microphone, _local);
                }

                lock (_gate)
                {
                    _stopping = false;
                    _interrupted = false;
                    _captureErrors.Clear();
                    _clock.Restart();
                    IsRecording = true;
                }
                _loopback?.StartRecording();
                _microphone?.StartRecording();
            }
            catch
            {
                StopSession();
                throw;
            }
        }
    }

    private void Connect(WasapiCapture capture, SpeechTrackWriter writer)
    {
        writer.SetSourceFormat(capture.WaveFormat);
        capture.DataAvailable += (_, e) =>
        {
            Exception? failure = null;
            lock (_gate)
            {
                if (_stopping) return;
                try { writer.Write(e.Buffer, 0, e.BytesRecorded, _clock.Elapsed); }
                catch (Exception ex) { failure = ex; }
            }

            if (failure != null) NotifyInterrupted(capture, failure);
        };
        capture.RecordingStopped += (_, e) => NotifyInterrupted(capture,
            e.Exception ?? new IOException("An audio stream stopped unexpectedly."));
    }

    private void NotifyInterrupted(WasapiCapture capture, Exception error)
    {
        lock (_gate)
        {
            if (_stopping || (capture != _loopback && capture != _microphone)) return;
            if (_interrupted) return;
            _captureErrors.Add(error);
            _interrupted = true;
        }

        CaptureInterrupted?.Invoke();
    }

    /// <summary>Peak mic and output levels since the previous call, on a scale between zero and one.</summary>
    public (float Me, float Remote) TakeLevels()
    {
        lock (_gate)
            return (_local?.TakePeakLevel() ?? 0f, _remote?.TakePeakLevel() ?? 0f);
    }

    public CaptureOutcome StopSession()
    {
        lock (_lifecycle)
        {
            WasapiCapture? loopback;
            WasapiCapture? microphone;
            SpeechTrackWriter? remote;
            SpeechTrackWriter? local;
            List<Exception> errors;
            lock (_gate)
            {
                _stopping = true;
                IsRecording = false;
                _clock.Stop();
                loopback = _loopback;
                microphone = _microphone;
                remote = _remote;
                local = _local;
                _loopback = null;
                _microphone = null;
                _remote = null;
                _local = null;
                errors = new List<Exception>(_captureErrors);
                _captureErrors.Clear();
            }

            // Ask both devices to stop before either Dispose waits on a capture thread.
            TryCleanup(loopback, capture => capture.StopRecording(), errors);
            TryCleanup(microphone, capture => capture.StopRecording(), errors);
            TryCleanup(loopback, capture => capture.Dispose(), errors);
            TryCleanup(microphone, capture => capture.Dispose(), errors);
            TryCleanup(remote, writer => writer.Dispose(), errors);
            TryCleanup(local, writer => writer.Dispose(), errors);
            return new CaptureOutcome(_clock.Elapsed, remote?.HasSignal == true, local?.HasSignal == true, errors.AsReadOnly());
        }
    }

    private static void TryCleanup<T>(T? resource, Action<T> cleanup, List<Exception> errors) where T : class
    {
        if (resource == null) return;
        try { cleanup(resource); }
        catch (Exception ex) { errors.Add(ex); }
    }

    public void Dispose() => StopSession();
}
