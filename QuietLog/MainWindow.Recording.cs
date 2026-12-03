using System.Collections.ObjectModel;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using QuietLog.Core.Models;
using QuietLog.Core.Policies;
using QuietLog.Core.Resources;
using QuietLog.Services;
using QuietLog.ViewModels;

namespace QuietLog;

public sealed partial class MainWindow
{
    private enum RecorderState { Idle, Recording, Transcribing, RetryNeeded }

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _meterTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly ObservableCollection<TranscriptRow> _livePinRows = new();

    private RecorderState _state;
    private bool _preparing;
    private bool _recoveryBusy;
    private bool _settingRecoveryModel;
    private CancellationTokenSource? _downloadCts;
    private RecordingSession? _session;
    private IReadOnlyList<RecordingSession> _pendingSessions = [];
    private double _meLevelShown;
    private double _remoteLevelShown;
    private bool _receivedRemoteSignal;
    private bool _receivedMicSignal;
    private bool _expectRemote;
    private bool _expectMic;

    private LocalModelProfile SelectedProfile => ProfileAt(ModelPicker.SelectedIndex);
    private LocalModelProfile RecoveryProfile => ProfileAt(RecoveryModelPicker.SelectedIndex);

    private static LocalModelProfile ProfileAt(int index) => index switch
    {
        0 => LocalModelProfile.FastTiny,
        2 => LocalModelProfile.AccurateSmall,
        _ => LocalModelProfile.BalancedBase
    };

    private static int ProfileIndex(LocalModelProfile profile) => profile switch
    {
        LocalModelProfile.FastTiny => 0,
        LocalModelProfile.AccurateSmall => 2,
        _ => 1
    };

    private void SelectDownloadedModel()
    {
        if (_whisper.IsModelDownloaded(SelectedProfile)) return;
        foreach (var index in new[] { 1, 0, 2 })
        {
            if (!_whisper.IsModelDownloaded(ProfileAt(index))) continue;
            ModelPicker.SelectedIndex = index;
            return;
        }
    }

    private void ApplyRecorderState()
    {
        var idle = _state == RecorderState.Idle;
        var recording = _state == RecorderState.Recording;
        var transcribing = _state == RecorderState.Transcribing;
        var recovery = _state == RecorderState.RetryNeeded;

        IdlePanel.Visibility = When(idle);
        RecordingCard.Visibility = When(recording);
        LiveRecordingBar.Visibility = When(recording);
        TranscribingCard.Visibility = When(transcribing || recovery);
        TranscribingRing.IsActive = transcribing;
        TranscribingRing.Visibility = When(transcribing);
        RecoveryOptions.Visibility = When(recovery);
        RetryButton.Visibility = When(recovery);
        RecoveryNoticeButton.Visibility = When(_pendingSessions.Count > 0 && idle);

        NewRecordingLabel.Text = recording ? AppStrings.ButtonCurrentRecording
            : transcribing ? AppStrings.Get("ProcessingHeading")
            : recovery ? AppStrings.Get("RecoveryHeading")
            : AppStrings.ButtonNewRecording;
        AutomationProperties.SetName(NewRecordingButton, NewRecordingLabel.Text);
        RecordHeading.Text = NewRecordingLabel.Text;
        LivePinsEmpty.Visibility = When(_livePinRows.Count == 0);
        RefreshModelState();
    }

    private void RefreshModelState()
    {
        var downloading = _downloadCts != null;
        var idle = _state == RecorderState.Idle;
        var ready = _whisper.IsModelDownloaded(SelectedProfile);

        ModelStateIcon.Glyph = ready ? "\uE73E" : "\uE896";
        ModelProfileText.Text = (ModelPicker.SelectedItem as ComboBoxItem)?.Content as string ?? string.Empty;
        if (!downloading)
            ModelStateText.Text = DescribeModel(SelectedProfile, ready);
        DownloadRow.Visibility = When(!ready || downloading);
        ModelProgress.Visibility = When(downloading && idle);
        ModelProgressText.Visibility = When(downloading && idle);
        DownloadModelButton.Visibility = When(!downloading && !ready);
        CancelDownloadButton.Visibility = When(downloading && idle);
        ModelPicker.IsEnabled = !downloading && !_preparing;
        RecordButton.Visibility = When(ready);
        RecordButton.IsEnabled = idle && ready && !downloading && !_preparing && !_recoveryBusy && _vault != null;
        RecordHint.Text = _vault == null ? AppStrings.Get("VaultRequiredForRecording") : AppStrings.Get("ModelRequiredForRecording");
        RecordHint.Visibility = When(_vault == null || !ready);

        if (_state != RecorderState.RetryNeeded) return;
        var recoveryReady = _whisper.IsModelDownloaded(RecoveryProfile);
        if (!downloading) RecoveryModelStatus.Text = DescribeModel(RecoveryProfile, recoveryReady);
        RecoveryModelPicker.IsEnabled = !downloading && !_recoveryBusy;
        RetryButton.IsEnabled = recoveryReady && !downloading && !_recoveryBusy && _vault != null;
        RecoveryDownloadButton.Visibility = When(!recoveryReady && !downloading);
        RecoveryRepairButton.Visibility = When(recoveryReady && !downloading);
        RecoveryCancelDownloadButton.Visibility = When(downloading);
        RecoveryProgress.Visibility = When(downloading);
        RecoveryProgressText.Visibility = When(downloading);
        DiscardRecoveryButton.IsEnabled = !downloading && !_recoveryBusy;
        DeferRecoveryButton.IsEnabled = !downloading && !_recoveryBusy;
    }

    private static string DescribeModel(LocalModelProfile profile, bool ready) => ready
        ? AppStrings.ModelStateReady
        : AppStrings.Format(nameof(AppStrings.ModelStateNotDownloadedFormat), WhisperTranscriptionService.ApproximateSizeMb(profile));

    private void ModelPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready) RefreshModelState();
    }

    private void RecoveryModelPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready && !_settingRecoveryModel) RefreshModelState();
    }

    private async void DownloadModelButton_Click(object sender, RoutedEventArgs e) => await DownloadModelAsync(SelectedProfile);
    private async void RecoveryDownload_Click(object sender, RoutedEventArgs e) => await DownloadModelAsync(RecoveryProfile);
    private async void RecoveryRepair_Click(object sender, RoutedEventArgs e) => await DownloadModelAsync(RecoveryProfile, replace: true);
    private void CancelDownloadButton_Click(object sender, RoutedEventArgs e) => _downloadCts?.Cancel();

    private async Task DownloadModelAsync(LocalModelProfile profile, bool replace = false)
    {
        if (_preparing || _downloadCts != null) return;
        var inRecovery = _state == RecorderState.RetryNeeded;
        var progress = inRecovery ? RecoveryProgress : ModelProgress;
        var progressText = inRecovery ? RecoveryProgressText : ModelProgressText;
        var stateText = inRecovery ? RecoveryModelStatus : ModelStateText;
        var approximateMb = WhisperTranscriptionService.ApproximateSizeMb(profile);
        using var cts = new CancellationTokenSource();
        _downloadCts = cts;
        stateText.Text = AppStrings.Format(nameof(AppStrings.DownloadingModelFormat), WhisperTranscriptionService.ModelName(profile));
        StatusText.Text = stateText.Text;
        progress.Value = 0;
        progress.IsIndeterminate = true;
        progressText.Text = AppStrings.Format(nameof(AppStrings.ModelDownloadProgressFormat), 0, approximateMb);
        RefreshModelState();
        try
        {
            await _whisper.DownloadModelAsync(profile, new Progress<long>(mb =>
            {
                if (_downloadCts != cts) return;
                progress.IsIndeterminate = false;
                progress.Value = Math.Min(100, mb * 100.0 / approximateMb);
                progressText.Text = AppStrings.Format(nameof(AppStrings.ModelDownloadProgressFormat), mb, approximateMb);
            }), cts.Token, force: replace);
            StatusText.Text = inRecovery ? AppStrings.Get("RecoveryModelReady") : AppStrings.StatusModelDownloaded;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            StatusText.Text = AppStrings.StatusModelDownloadCancelled;
        }
        catch (Exception)
        {
            StatusText.Text = AppStrings.StatusModelDownloadFailed;
        }
        finally
        {
            _downloadCts = null;
            RefreshModelState();
            if (_closeAfterDownload) Close();
        }
    }

    private async void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        if (_vault == null || _purchaseInProgress || _preparing || _recoveryBusy ||
            _downloadCts != null || _state != RecorderState.Idle) return;
        var profile = SelectedProfile;
        if (!_whisper.IsModelDownloaded(profile))
        {
            RefreshModelState();
            return;
        }

        _preparing = true;
        RefreshModelState();
        try
        {
            if (!await _whisper.ValidateModelAsync(profile))
            {
                StatusText.Text = AppStrings.Get("ModelRepairNeeded");
                return;
            }

            var available = await Task.Run(_audio.GetAvailableDevices);
            if (available.Outputs.Count == 0 && available.Microphones.Count == 0)
            {
                StatusText.Text = AppStrings.Get("NoCaptureDevices");
                return;
            }

            var consentNote = new TextBlock { TextWrapping = TextWrapping.Wrap };
            var copy = new Button { Content = AppStrings.Get("CopyConsentNote") };
            copy.Click += (_, _) => consentNote.Text = TryCopyToClipboard(AppStrings.ConsentNoticeText)
                ? AppStrings.StatusConsentCopied : AppStrings.StatusClipboardBusy;
            var microphone = CreateSourcePicker(AppStrings.Get("MicrophoneSourceLabel"), available.Microphones);
            var output = CreateSourcePicker(AppStrings.Get("SystemAudioSourceLabel"), available.Outputs);
            var content = new StackPanel { Spacing = 12 };
            content.Children.Add(new TextBlock { Text = AppStrings.DialogBeforeRecordingContent, TextWrapping = TextWrapping.Wrap });
            content.Children.Add(microphone);
            content.Children.Add(output);
            content.Children.Add(copy);
            content.Children.Add(consentNote);

            var consent = new ContentDialog
            {
                XamlRoot = Content.XamlRoot,
                Title = AppStrings.DialogBeforeRecordingTitle,
                Content = content,
                PrimaryButtonText = AppStrings.ButtonStartRecording,
                CloseButtonText = AppStrings.DialogCancel,
                DefaultButton = ContentDialogButton.Close
            };
            void UpdateStartButton() => consent.IsPrimaryButtonEnabled = PickedSource(output) != null || PickedSource(microphone) != null;
            output.SelectionChanged += (_, _) => UpdateStartButton();
            microphone.SelectionChanged += (_, _) => UpdateStartButton();
            UpdateStartButton();
            if (await consent.ShowAsync() != ContentDialogResult.Primary) return;

            var devices = new CaptureDevices(PickedSource(output), PickedSource(microphone));
            var captureMic = devices.Microphone != null;
            if (captureMic)
            {
                var access = await MicrophoneAccessService.RequestAsync();
                if (access == MicrophoneAccess.Denied)
                {
                    if (!await ShowMicrophoneBlockedAsync(devices.Output != null)) return;
                    captureMic = false;
                }
                else if (access == MicrophoneAccess.NoMicrophone)
                {
                    if (devices.Output == null)
                    {
                        StatusText.Text = AppStrings.Get("NoCaptureDevices");
                        return;
                    }
                    captureMic = false;
                }
            }

            if (_whisper.IsModelDownloaded(profile))
                StartRecording(profile, captureMic, devices);
        }
        catch (Exception ex) when (MicrophoneAccessService.IsAccessDenied(ex))
        {
            await ShowMicrophoneBlockedAsync(canRecordOutput: false);
        }
        catch (Exception ex)
        {
            StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusAudioErrorFormat), ex.Message);
        }
        finally
        {
            _preparing = false;
            ApplyRecorderState();
        }
    }

    private static string DeviceLabel(string? name) => name ?? AppStrings.Get("CaptureSourceUnavailable");

    private static ComboBox CreateSourcePicker(string label, IReadOnlyList<CaptureEndpoint> endpoints)
    {
        var picker = new ComboBox
        {
            Header = label,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsEnabled = endpoints.Count > 0
        };
        AutomationProperties.SetName(picker, label);
        foreach (var endpoint in endpoints)
            picker.Items.Add(new ComboBoxItem { Content = endpoint.Name, Tag = endpoint });
        picker.Items.Add(new ComboBoxItem
        {
            Content = endpoints.Count > 0 ? AppStrings.Get("SkipAudioSource") : AppStrings.Get("CaptureSourceUnavailable")
        });
        picker.SelectedIndex = 0;
        return picker;
    }

    private static CaptureEndpoint? PickedSource(ComboBox picker) =>
        (picker.SelectedItem as ComboBoxItem)?.Tag as CaptureEndpoint;

    private void StartRecording(LocalModelProfile profile, bool captureMic, CaptureDevices devices)
    {
        var started = DateTime.UtcNow;
        var title = AppStrings.Format(nameof(AppStrings.DefaultMeetingTitleFormat), started.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
        var session = _sessions.Create(title, started, profile.ToString(), captureMic);
        try
        {
            _audio.StartSession(_sessions.GetDirectory(session), devices, captureMic);
        }
        catch
        {
            _sessions.Release(session);
            throw;
        }

        _session = session;
        _state = RecorderState.Recording;
        _livePinRows.Clear();
        _meLevelShown = _remoteLevelShown = 0;
        _receivedMicSignal = _receivedRemoteSignal = false;
        _expectMic = captureMic;
        _expectRemote = devices.Output != null;
        MeLevel.Value = RemoteLevel.Value = 0;
        MeDeviceText.Text = DeviceLabel(captureMic ? devices.Microphone?.Name : null);
        RemoteDeviceText.Text = DeviceLabel(devices.Output?.Name);
        TimerText.Text = FormatElapsed(TimeSpan.Zero);
        UpdateSignalStatus(TimeSpan.Zero);
        _timer.Start();
        _meterTimer.Start();
        StatusText.Text = AppStrings.StatusRecordingOffline;
        ShowRecordPanel();
    }

    private async Task<bool> ShowMicrophoneBlockedAsync(bool canRecordOutput)
    {
        StatusText.Text = AppStrings.StatusMicrophoneBlocked;
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = AppStrings.DialogMicrophoneBlockedTitle,
            Content = new TextBlock { Text = AppStrings.DialogMicrophoneBlockedContent, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = AppStrings.DialogOpenSettings,
            SecondaryButtonText = canRecordOutput ? AppStrings.Get("RecordOutputOnly") : string.Empty,
            CloseButtonText = AppStrings.DialogCancel,
            DefaultButton = ContentDialogButton.Close
        };
        var choice = await dialog.ShowAsync();
        if (choice == ContentDialogResult.Primary)
            await Windows.System.Launcher.LaunchUriAsync(new Uri(MicrophoneAccessService.SettingsUri));
        return choice == ContentDialogResult.Secondary;
    }

    private void Timer_Tick(object? sender, object e)
    {
        if (_state != RecorderState.Recording) return;
        var elapsed = _audio.Elapsed;
        TimerText.Text = FormatElapsed(elapsed);
        UpdateSignalStatus(elapsed);
        if (FreeTierPolicy.ShouldStopRecording(_isPro, elapsed))
            _ = StopAndTranscribeAsync();
    }

    private void UpdateSignalStatus(TimeSpan elapsed)
    {
        const double waitSeconds = 8;
        var waitingForSignal = elapsed.TotalSeconds >= waitSeconds;
        var note = (!_expectMic, !_expectRemote, waitingForSignal && !_receivedMicSignal, waitingForSignal && !_receivedRemoteSignal) switch
        {
            (true, _, _, _) => AppStrings.Get("RecordingWithoutMicrophone"),
            (_, true, _, _) => AppStrings.Get("RecordingWithoutSystemAudio"),
            (_, _, true, true) => AppStrings.Get("NoAudioSignal"),
            (_, _, _, true) => AppStrings.Get("NoSystemAudioSignal"),
            (_, _, true, _) => AppStrings.Get("NoMicrophoneSignal"),
            _ => string.Empty
        };
        CaptureWarningText.Text = note;
        CaptureWarningText.Visibility = When(note.Length > 0);
        if (FreeTierPolicy.ShouldShowLimitWarning(_isPro, elapsed))
        {
            StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusRecordingLimitWarningFormat), FormatElapsed(elapsed));
        }
        else if (FreeTierPolicy.ShouldStopRecording(_isPro, elapsed))
        {
            StatusText.Text = AppStrings.StatusFreeLimitReached;
        }
        else
        {
            StatusText.Text = note.Length > 0 ? note : AppStrings.Get("RecordingOnThisDevice");
        }
    }

    private void MeterTimer_Tick(object? sender, object e)
    {
        var (me, remote) = _audio.TakeLevels();
        _receivedMicSignal |= me > 0.0005f;
        _receivedRemoteSignal |= remote > 0.0005f;
        _meLevelShown = Math.Max(ToMeter(me), _meLevelShown * 0.8);
        _remoteLevelShown = Math.Max(ToMeter(remote), _remoteLevelShown * 0.8);
        MeLevel.Value = _meLevelShown;
        RemoteLevel.Value = _remoteLevelShown;
    }

    private static double ToMeter(float peak) => peak <= 0 ? 0 : Math.Clamp((20 * Math.Log10(peak) + 60) / 60, 0, 1);

    private static string FormatElapsed(TimeSpan elapsed) =>
        FormattableString.Invariant($"{(long)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}");

    private async void StopButton_Click(object sender, RoutedEventArgs e) => await StopAndTranscribeAsync();
    private async void RetryButton_Click(object sender, RoutedEventArgs e) => await StopAndTranscribeAsync();

    private async Task StopAndTranscribeAsync(bool interrupted = false)
    {
        if (_session is not { } session || _vault is not { } vault || _downloadCts != null || _recoveryBusy ||
            _state is not (RecorderState.Recording or RecorderState.RetryNeeded)) return;

        var stoppingRecording = _state == RecorderState.Recording;
        var profile = stoppingRecording && Enum.TryParse<LocalModelProfile>(session.ModelProfile, out var recordedProfile)
            ? recordedProfile : RecoveryProfile;
        if (!stoppingRecording && !_whisper.IsModelDownloaded(profile)) return;
        _state = RecorderState.Transcribing;
        _timer.Stop();
        _meterTimer.Stop();
        SetTranscribingStatus(AppStrings.StatusPreparingWhisper);
        ApplyRecorderState();

        MeetingSummary? saved = null;
        try
        {
            if (stoppingRecording)
            {
                var outcome = await Task.Run(_audio.StopSession);
                session = session with { Duration = outcome.Duration, Interrupted = interrupted || outcome.HadError };
            }
            _session = session = session with { ModelProfile = profile.ToString() };
            await Task.Run(() => _sessions.Save(session));
            SetTranscribingStatus(AppStrings.StatusTranscribing);
            var modelPath = _whisper.GetModelPath(profile);

            saved = await Task.Run(async () =>
            {
                var committed = vault.GetMeetingBySession(session.Id);
                if (committed != null) return committed;

                var audio = _sessions.GetAudio(session);
                if (audio.Remote == null && audio.Microphone == null && session.Pins.Count == 0)
                    throw new InvalidOperationException(AppStrings.Get("NoRecoverableAudio"));

                List<TranscriptSegment> remote = audio.Remote == null ? [] : await _whisper.TranscribeWavAsync(
                    audio.Remote.Path, AppStrings.SpeakerRemote, modelPath, speakerId: TranscriptSpeaker.Remote);
                List<TranscriptSegment> microphone = audio.Microphone == null ? [] : await _whisper.TranscribeWavAsync(
                    audio.Microphone.Path, AppStrings.SpeakerMe, modelPath, speakerId: TranscriptSpeaker.Me);
                var warnings = CaptureWarnings.None;
                if (audio.Remote == null || remote.Count == 0) warnings |= CaptureWarnings.RemoteMissing;
                if (audio.Microphone == null || microphone.Count == 0) warnings |= CaptureWarnings.MicrophoneMissing;
                if (session.Interrupted || audio.HasUnusableTracks || audio.Remote?.WasRepaired == true ||
                    audio.Microphone?.WasRepaired == true)
                    warnings |= CaptureWarnings.Interrupted;
                if (remote.Count == 0 && microphone.Count == 0) warnings |= CaptureWarnings.NoSpeech;

                var segments = FreeTierPolicy.MergeChronologically(session.Pins, remote, microphone);
                var duration = new[] { session.Duration ?? TimeSpan.Zero, audio.Remote?.Duration ?? TimeSpan.Zero,
                    audio.Microphone?.Duration ?? TimeSpan.Zero, segments.LastOrDefault()?.End ?? TimeSpan.Zero }.Max();
                var meetingId = vault.SaveMeeting(SessionTitle(session), (int)Math.Ceiling(duration.TotalSeconds),
                    segments, capturedUtc: session.StartedUtc, sourceSessionId: session.Id, captureWarnings: warnings);
                return vault.GetMeeting(meetingId);
            });

            var removed = await RemoveSessionAudioAsync(session);
            _session = null;
            _state = RecorderState.Idle;
            StatusText.Text = removed ? AppStrings.Get("MeetingSaved") : AppStrings.Get("AudioCleanupDeferred");
        }
        catch (Exception ex)
        {
            _state = RecorderState.RetryNeeded;
            SelectRecoveryModel(profile);
            RecoveryTitleText.Text = SessionTitle(session);
            SetTranscribingStatus(AppStrings.Format(nameof(AppStrings.StatusTranscriptionFailedFormat), ex.Message));
        }
        finally
        {
            ApplyRecorderState();
        }

        if (saved != null)
        {
            var inRecorder = RecordPanel.Visibility == Visibility.Visible;
            await RefreshRecoveryAsync(offerRecovery: false);
            if (_state == RecorderState.Idle && inRecorder && RecordPanel.Visibility == Visibility.Visible)
            {
                VaultSearchBox.Text = string.Empty;
                await RefreshVaultListAsync(selectId: saved.Id);
                if (RecordPanel.Visibility == Visibility.Visible) await ShowMeetingAsync(saved);
            }
            else
            {
                await RefreshVaultListAsync();
            }
        }
    }

    private async Task<bool> RemoveSessionAudioAsync(RecordingSession session)
    {
        try
        {
            await Task.Run(() => _sessions.Delete(session));
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        finally
        {
            _sessions.Release(session);
        }
    }

    private void SetTranscribingStatus(string text)
    {
        TranscribingText.Text = text;
        StatusText.Text = text;
    }

    private async Task RefreshRecoveryAsync(bool offerRecovery)
    {
        if (_recoveryBusy) return;
        _recoveryBusy = true;
        ApplyRecorderState();
        try
        {
            var vault = _vault;
            var pending = await Task.Run(() =>
            {
                var items = new List<RecordingSession>();
                foreach (var pendingSession in _sessions.FindPending())
                {
                    if (vault?.GetMeetingBySession(pendingSession.Id) == null)
                    {
                        items.Add(pendingSession);
                    }
                    else if (_sessions.TryClaim(pendingSession))
                    {
                        try { _sessions.Delete(pendingSession); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                        finally { _sessions.Release(pendingSession); }
                    }
                }
                return items;
            });
            _pendingSessions = pending;
            if (offerRecovery && _state == RecorderState.Idle && pending.Count > 0)
                OpenPendingSession();
        }
        catch (Exception ex)
        {
            StatusText.Text = AppStrings.Format("RecoveryScanFailedFormat", ex.Message);
        }
        finally
        {
            _recoveryBusy = false;
            ApplyRecorderState();
        }
    }

    private void OpenPendingSession()
    {
        if (_pendingSessions.Count == 0 || _state != RecorderState.Idle) return;
        try
        {
            var session = _pendingSessions[0];
            if (!_sessions.TryClaim(session))
            {
                StatusText.Text = AppStrings.Get("RecoveryInUse");
                return;
            }
            _session = session with { Interrupted = session.Interrupted || session.Duration == null };
            _state = RecorderState.RetryNeeded;
            RecoveryTitleText.Text = SessionTitle(session);
            SelectRecoveryModel(Enum.TryParse<LocalModelProfile>(session.ModelProfile, out var profile) ? profile : SelectedProfile);
            SetTranscribingStatus(AppStrings.Get("RecordingRecovered"));
            ShowRecordPanel();
            ApplyRecorderState();
        }
        catch (Exception ex)
        {
            StatusText.Text = AppStrings.Format("RecoveryScanFailedFormat", ex.Message);
        }
    }

    private void SelectRecoveryModel(LocalModelProfile profile)
    {
        _settingRecoveryModel = true;
        RecoveryModelPicker.SelectedIndex = ProfileIndex(profile);
        _settingRecoveryModel = false;
    }

    private static string SessionTitle(RecordingSession session) => string.IsNullOrWhiteSpace(session.Title)
        ? AppStrings.Format(nameof(AppStrings.DefaultMeetingTitleFormat), session.StartedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
        : session.Title;

    private async void RecoveryNotice_Click(object sender, RoutedEventArgs e) => await RefreshRecoveryAsync(offerRecovery: true);

    private async void DeferRecovery_Click(object sender, RoutedEventArgs e)
    {
        if (_state != RecorderState.RetryNeeded || _session == null || _downloadCts != null || _recoveryBusy) return;
        _sessions.Release(_session);
        _session = null;
        _state = RecorderState.Idle;
        StatusText.Text = AppStrings.Get("RecordingDeferred");
        ApplyRecorderState();
        await RefreshRecoveryAsync(offerRecovery: false);
    }

    private async void DiscardRecovery_Click(object sender, RoutedEventArgs e)
    {
        if (_state != RecorderState.RetryNeeded || _session is not { } session || _downloadCts != null || _recoveryBusy) return;
        _recoveryBusy = true;
        ApplyRecorderState();
        try
        {
            if (!await ConfirmAsync(AppStrings.Get("DiscardRecordingTitle"), AppStrings.Get("DiscardRecordingBody"), AppStrings.Get("DiscardAction")))
                return;
            var removed = await RemoveSessionAudioAsync(session);
            _session = null;
            _state = RecorderState.Idle;
            StatusText.Text = removed ? AppStrings.Get("RecordingDiscarded") : AppStrings.Get("RecordingDiscardDeferred");
        }
        catch (Exception ex)
        {
            StatusText.Text = AppStrings.Format("RecordingDiscardFailedFormat", ex.Message);
        }
        finally
        {
            _recoveryBusy = false;
            ApplyRecorderState();
        }
        await RefreshRecoveryAsync(offerRecovery: true);
    }

    private void AddLivePin(TranscriptPin kind)
    {
        if (_state != RecorderState.Recording || _session is not { } session) return;
        var elapsed = _audio.Elapsed;
        var tag = kind == TranscriptPin.Decision ? AppStrings.TagDecision : AppStrings.TagAction;
        var pin = new TranscriptSegment(elapsed, elapsed, AppStrings.SpeakerPin,
            AppStrings.Format(nameof(AppStrings.PinMarkedTextFormat), tag, FormatElapsed(elapsed)), tag,
            SpeakerId: TranscriptSpeaker.Pin, PinId: kind);
        _session = session with { Pins = [.. session.Pins, pin] };
        _livePinRows.Add(TranscriptRow.From(pin));
        LivePinsEmpty.Visibility = Visibility.Collapsed;
        try
        {
            _sessions.Save(_session);
            StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusPinnedFormat), tag, FormatElapsed(elapsed));
        }
        catch (Exception ex)
        {
            StatusText.Text = AppStrings.Format("PinRecoveryWriteFailedFormat", ex.Message);
        }
    }

    private void PinDecision_Click(object sender, RoutedEventArgs e) => AddLivePin(TranscriptPin.Decision);
    private void PinAction_Click(object sender, RoutedEventArgs e) => AddLivePin(TranscriptPin.Action);

    private void Consent_Click(object sender, RoutedEventArgs e) =>
        StatusText.Text = TryCopyToClipboard(AppStrings.ConsentNoticeText) ? AppStrings.StatusConsentCopied : AppStrings.StatusClipboardBusy;
}
