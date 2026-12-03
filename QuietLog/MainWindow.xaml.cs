using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using QuietLog.Core.Models;
using QuietLog.Core.Policies;
using QuietLog.Core.Resources;
using QuietLog.Core.Services;
using QuietLog.Core.Utilities;
using QuietLog.Interop;
using QuietLog.Services;
using QuietLog.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;

namespace QuietLog;

public sealed partial class MainWindow : Window
{
    private enum RecorderState { Idle, Recording, Transcribing, RetryNeeded }

    private const string ReadyGlyph = "";    // CheckMark
    private const string DownloadGlyph = ""; // Download

    private readonly AudioCaptureService _audio = new();
    private readonly WhisperTranscriptionService _whisper = new();
    private readonly VaultDatabaseService _vault = new();
    private readonly StoreLicenseService _license = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _meterTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly SemaphoreSlim _stopLock = new(1, 1);
    private readonly List<TranscriptSegment> _livePins = new();
    private readonly ObservableCollection<TranscriptRow> _livePinRows = new();

    private RecorderState _state = RecorderState.Idle;
    private bool _ready;
    private bool _isPro;
    private bool _preparing;
    private bool _purchaseInProgress;
    private bool _suppressMeetingSelection;
    private CancellationTokenSource? _downloadCts;
    private string? _modelPath;
    private (string? Remote, string? Me)? _pendingAudio;
    private int _pendingDuration;
    private string? _activeSessionDir;
    private DateTime _sessionStartUtc;
    private string _recordingTitle = AppStrings.UntitledMeeting;
    private double _meLevelShown;
    private double _remoteLevelShown;

    private long? _selectedMeetingId;
    private string _activeTitle = AppStrings.UntitledMeeting;
    private List<TranscriptSegment> _currentSegments = new();
    private List<TranscriptRow> _transcriptRows = new();

    public MainWindow()
    {
        InitializeComponent();
        Title = AppStrings.WindowTitle;
        WindowSizeHelper.ApplyStartupSize(AppWindow, WinRT.Interop.WindowNative.GetWindowHandle(this),
            width: 1200, height: 800, minWidth: 760, minHeight: 560);
        AppWindow.Closing += (_, e) =>
        {
            if (_state is RecorderState.Recording or RecorderState.Transcribing || _stopLock.CurrentCount == 0)
            {
                e.Cancel = true;
                StatusText.Text = AppStrings.StatusFinishBeforeClosing;
                return;
            }
            if (_purchaseInProgress || _preparing)
            {
                e.Cancel = true;
                return;
            }
            _downloadCts?.Cancel();
        };
        _audio.CaptureInterrupted += () => DispatcherQueue.TryEnqueue(() =>
        {
            if (_state == RecorderState.Recording && _stopLock.CurrentCount != 0)
                _ = StopAndTranscribeAsync(interrupted: true);
        });

        _timer.Tick += Timer_Tick;
        _meterTimer.Tick += MeterTimer_Tick;
        LivePinsList.ItemsSource = _livePinRows;
        Closed += (_, _) =>
        {
            _timer.Stop();
            _meterTimer.Stop();
            _audio.Dispose();
            _stopLock.Dispose();
        };

        SelectDownloadedModel();
        _ready = true;
        ApplyRecorderState();
        _ = InitializeStateAsync();
    }

    private async Task InitializeStateAsync()
    {
        try
        {
            RefreshVaultList();
            _isPro = await _license.IsProUnlockedAsync(WinRT.Interop.WindowNative.GetWindowHandle(this));
            if (_isPro || !_license.IsConfigured) ProCard.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusStartupWarningFormat), ex.Message);
        }
    }

    // ---------- Speech model ----------

    private LocalModelProfile SelectedProfile => ModelPicker.SelectedIndex switch
    {
        0 => LocalModelProfile.FastTiny,
        2 => LocalModelProfile.AccurateSmall,
        _ => LocalModelProfile.BalancedBase
    };

    /// <summary>Starts on a model that is already on this PC, so a returning user can record straight away.</summary>
    private void SelectDownloadedModel()
    {
        if (_whisper.IsModelDownloaded(SelectedProfile)) return;
        foreach (var (index, profile) in new[] { (1, LocalModelProfile.BalancedBase), (0, LocalModelProfile.FastTiny), (2, LocalModelProfile.AccurateSmall) })
        {
            if (!_whisper.IsModelDownloaded(profile)) continue;
            ModelPicker.SelectedIndex = index;
            return;
        }
    }

    private void RefreshModelState()
    {
        var downloading = _downloadCts != null;
        var modelReady = !downloading && _whisper.IsModelDownloaded(SelectedProfile);

        ModelStateIcon.Glyph = modelReady ? ReadyGlyph : DownloadGlyph;
        if (modelReady && Application.Current.Resources["SystemFillColorSuccessBrush"] is Brush success)
            ModelStateIcon.Foreground = success;
        else
            ModelStateIcon.ClearValue(IconElement.ForegroundProperty);

        if (!downloading)
        {
            ModelStateText.Text = modelReady
                ? AppStrings.ModelStateReady
                : AppStrings.Format(nameof(AppStrings.ModelStateNotDownloadedFormat),
                    WhisperTranscriptionService.ApproximateSizeMb(SelectedProfile));
        }

        DownloadRow.Visibility = modelReady ? Visibility.Collapsed : Visibility.Visible;
        ModelProgress.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        ModelProgressText.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        DownloadModelButton.Visibility = downloading ? Visibility.Collapsed : Visibility.Visible;
        CancelDownloadButton.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        ModelPicker.IsEnabled = !downloading && !_preparing;

        RecordButton.IsEnabled = modelReady && !_preparing;
        RecordHint.Visibility = modelReady ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ModelPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready) RefreshModelState();
    }

    private async void DownloadModelButton_Click(object sender, RoutedEventArgs e)
    {
        if (_downloadCts != null || _preparing) return;
        var profile = SelectedProfile;
        var approximateMb = WhisperTranscriptionService.ApproximateSizeMb(profile);
        var cts = new CancellationTokenSource();
        _downloadCts = cts;

        var downloadingText = AppStrings.Format(nameof(AppStrings.DownloadingModelFormat), WhisperTranscriptionService.ModelName(profile));
        ModelStateText.Text = downloadingText;
        StatusText.Text = downloadingText;
        ModelProgress.Value = 0;
        ModelProgress.IsIndeterminate = true;
        ModelProgressText.Text = AppStrings.Format(nameof(AppStrings.ModelDownloadProgressFormat), 0, approximateMb);
        RefreshModelState();

        try
        {
            await _whisper.DownloadModelAsync(profile, new Progress<long>(mb =>
            {
                if (_downloadCts != cts) return;
                ModelProgress.IsIndeterminate = false;
                ModelProgress.Value = Math.Min(100, mb * 100.0 / approximateMb);
                ModelProgressText.Text = AppStrings.Format(nameof(AppStrings.ModelDownloadProgressFormat), mb, approximateMb);
            }), cts.Token);
            StatusText.Text = AppStrings.StatusModelDownloaded;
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
            cts.Dispose();
            RefreshModelState();
        }
    }

    private void CancelDownloadButton_Click(object sender, RoutedEventArgs e) => _downloadCts?.Cancel();

    // ---------- Recording ----------

    private void ApplyRecorderState()
    {
        IdlePanel.Visibility = _state == RecorderState.Idle ? Visibility.Visible : Visibility.Collapsed;
        RecordingCard.Visibility = _state == RecorderState.Recording ? Visibility.Visible : Visibility.Collapsed;
        TranscribingCard.Visibility = _state is RecorderState.Transcribing or RecorderState.RetryNeeded
            ? Visibility.Visible
            : Visibility.Collapsed;
        TranscribingRing.IsActive = _state == RecorderState.Transcribing;
        TranscribingRing.Visibility = _state == RecorderState.Transcribing ? Visibility.Visible : Visibility.Collapsed;
        RetryButton.Visibility = _state == RecorderState.RetryNeeded ? Visibility.Visible : Visibility.Collapsed;
        LivePinsEmpty.Visibility = _livePinRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NewRecordingLabel.Text = _state == RecorderState.Idle ? AppStrings.ButtonNewRecording : AppStrings.ButtonCurrentRecording;
        RefreshModelState();
    }

    private async void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        if (_purchaseInProgress || _preparing || _downloadCts != null || _state != RecorderState.Idle) return;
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
            var consent = new ContentDialog
            {
                XamlRoot = Content.XamlRoot,
                Title = AppStrings.DialogBeforeRecordingTitle,
                Content = new TextBlock { Text = AppStrings.DialogBeforeRecordingContent, TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = AppStrings.DialogContinue,
                CloseButtonText = AppStrings.DialogCancel,
                DefaultButton = ContentDialogButton.Primary
            };
            if (await consent.ShowAsync() != ContentDialogResult.Primary) return;

            switch (await MicrophoneAccessService.RequestAsync())
            {
                case MicrophoneAccess.Denied:
                    await ShowMicrophoneBlockedAsync();
                    return;
                case MicrophoneAccess.NoMicrophone:
                    StatusText.Text = AppStrings.StatusNoMicrophone;
                    return;
            }

            if (!_whisper.IsModelDownloaded(profile)) return;
            _modelPath = _whisper.GetModelPath(profile);
            StartRecording();
        }
        catch (Exception ex) when (MicrophoneAccessService.IsAccessDenied(ex))
        {
            await ShowMicrophoneBlockedAsync();
        }
        catch (Exception ex) when (MicrophoneAccessService.IsNoMicrophone(ex))
        {
            StatusText.Text = AppStrings.StatusNoMicrophone;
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

    private void StartRecording()
    {
        _livePins.Clear();
        _livePinRows.Clear();
        _sessionStartUtc = DateTime.UtcNow;
        _recordingTitle = AppStrings.Format(
            nameof(AppStrings.DefaultMeetingTitleFormat),
            _sessionStartUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _activeSessionDir = Path.Combine(appData, "QuietLog", "Sessions",
            _sessionStartUtc.ToString("yyyyMMdd_HHmmss_fffffff", CultureInfo.InvariantCulture));

        _audio.StartSession(_activeSessionDir);
        _state = RecorderState.Recording;
        _meLevelShown = 0;
        _remoteLevelShown = 0;
        MeLevel.Value = 0;
        RemoteLevel.Value = 0;
        TimerText.Text = "00:00:00";
        _timer.Start();
        _meterTimer.Start();
        StatusText.Text = AppStrings.StatusRecordingOffline;
        ShowRecordPanel();
    }

    private async Task ShowMicrophoneBlockedAsync()
    {
        StatusText.Text = AppStrings.StatusMicrophoneBlocked;
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = AppStrings.DialogMicrophoneBlockedTitle,
            Content = new TextBlock { Text = AppStrings.DialogMicrophoneBlockedContent, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = AppStrings.DialogOpenSettings,
            CloseButtonText = AppStrings.DialogCancel,
            DefaultButton = ContentDialogButton.Primary
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await Windows.System.Launcher.LaunchUriAsync(new Uri(MicrophoneAccessService.SettingsUri));
    }

    private void Timer_Tick(object? sender, object e)
    {
        var elapsed = DateTime.UtcNow - _sessionStartUtc;
        var elapsedStr = elapsed.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
        TimerText.Text = elapsedStr;
        StatusText.Text = FreeTierPolicy.ShouldShowLimitWarning(_isPro, elapsed)
            ? AppStrings.Format(nameof(AppStrings.StatusRecordingLimitWarningFormat), elapsedStr)
            : AppStrings.Format(nameof(AppStrings.StatusRecordingActiveFormat), elapsedStr);

        if (FreeTierPolicy.ShouldStopRecording(_isPro, elapsed))
        {
            StatusText.Text = AppStrings.StatusFreeLimitReached;
            _ = StopAndTranscribeAsync();
        }
    }

    private void MeterTimer_Tick(object? sender, object e)
    {
        var (me, remote) = _audio.TakeLevels();
        _meLevelShown = Math.Max(ToMeter(me), _meLevelShown * 0.8);
        _remoteLevelShown = Math.Max(ToMeter(remote), _remoteLevelShown * 0.8);
        MeLevel.Value = _meLevelShown;
        RemoteLevel.Value = _remoteLevelShown;
    }

    /// <summary>Maps a peak sample to a 0–1 meter on a 60 dB scale, so normal speech fills about half of it.</summary>
    private static double ToMeter(float peak)
        => peak <= 0 ? 0 : Math.Clamp((20 * Math.Log10(peak) + 60) / 60, 0, 1);

    private async void StopButton_Click(object sender, RoutedEventArgs e) => await StopAndTranscribeAsync();

    private async void RetryButton_Click(object sender, RoutedEventArgs e) => await StopAndTranscribeAsync();

    private async Task StopAndTranscribeAsync(bool interrupted = false)
    {
        if (!await _stopLock.WaitAsync(0)) return;
        MeetingSummary? saved = null;
        try
        {
            if (_state != RecorderState.Recording && _pendingAudio == null) return;
            _timer.Stop();
            _meterTimer.Stop();
            _state = RecorderState.Transcribing;
            ApplyRecorderState();
            ShowRecordPanel();
            SetTranscribingStatus(AppStrings.StatusPreparingWhisper);

            var sessionDir = _activeSessionDir!;
            if (_pendingAudio == null)
            {
                _pendingDuration = (int)(DateTime.UtcNow - _sessionStartUtc).TotalSeconds;
                _pendingAudio = await Task.Run(() => _audio.StopAndResample(sessionDir));
            }
            var (remote16k, me16k) = _pendingAudio.Value;
            var modelPath = _modelPath!;

            SetTranscribingStatus(AppStrings.StatusTranscribing);
            var remoteSegs = remote16k != null
                ? await _whisper.TranscribeWavAsync(remote16k, AppStrings.SpeakerRemote, modelPath)
                : new List<TranscriptSegment>();
            var meSegs = me16k != null
                ? await _whisper.TranscribeWavAsync(me16k, AppStrings.SpeakerMe, modelPath)
                : new List<TranscriptSegment>();

            var segments = FreeTierPolicy.MergeChronologically(_livePins, remoteSegs, meSegs);
            var meetingId = _vault.SaveMeeting(_recordingTitle, _pendingDuration, segments);
            _pendingAudio = null;
            foreach (var path in new[] { remote16k, me16k })
            {
                try { if (path != null) File.Delete(path); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            _state = RecorderState.Idle;
            saved = _vault.ListRecentMeetings().FirstOrDefault(m => m.Id == meetingId);
            StatusText.Text = interrupted
                ? AppStrings.StatusAudioInterruptedSaved
                : AppStrings.Format(nameof(AppStrings.StatusSavedLocallyFormat), segments.Count);
        }
        catch (Exception ex)
        {
            _state = _pendingAudio != null ? RecorderState.RetryNeeded : RecorderState.Idle;
            SetTranscribingStatus(AppStrings.Format(nameof(AppStrings.StatusTranscriptionFailedFormat), ex.Message));
        }
        finally
        {
            ApplyRecorderState();
            _stopLock.Release();
        }

        if (saved != null)
        {
            RefreshVaultList(VaultSearchBox.Text, saved.Id);
            ShowMeeting(saved);
        }
    }

    private void SetTranscribingStatus(string text)
    {
        TranscribingText.Text = text;
        StatusText.Text = text;
    }

    private void AddLivePin(string tag)
    {
        if (_state != RecorderState.Recording || _stopLock.CurrentCount == 0) return;
        var elapsed = DateTime.UtcNow - _sessionStartUtc;
        var elapsedStr = elapsed.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
        var pin = new TranscriptSegment(
            elapsed,
            elapsed,
            AppStrings.SpeakerPin,
            AppStrings.Format(nameof(AppStrings.PinMarkedTextFormat), tag, elapsedStr),
            tag);
        _livePins.Add(pin);
        _livePinRows.Add(TranscriptRow.From(pin));
        LivePinsEmpty.Visibility = Visibility.Collapsed;
        StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusPinnedFormat), tag, elapsedStr);
    }

    private void PinDecision_Click(object sender, RoutedEventArgs e) => AddLivePin(AppStrings.TagDecision);
    private void PinAction_Click(object sender, RoutedEventArgs e) => AddLivePin(AppStrings.TagAction);

    private void Consent_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = TryCopyToClipboard(AppStrings.ConsentNoticeText)
            ? AppStrings.StatusConsentCopied
            : AppStrings.StatusClipboardBusy;
    }

    private void HideFromShareToggle_Toggled(object sender, RoutedEventArgs e)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WindowPrivacyHelper.SetHiddenFromScreenShare(hwnd, HideFromShareToggle.IsOn);
    }

    // ---------- Meetings ----------

    private void NewRecordingButton_Click(object sender, RoutedEventArgs e) => ShowRecordPanel();

    private void ShowRecordPanel()
    {
        _suppressMeetingSelection = true;
        MeetingsList.SelectedItem = null;
        _suppressMeetingSelection = false;
        _selectedMeetingId = null;
        MeetingPanel.Visibility = Visibility.Collapsed;
        RecordPanel.Visibility = Visibility.Visible;
    }

    private void RefreshVaultList(string? query = null, long? selectId = null)
    {
        var items = _vault.ListRecentMeetings(query).Select(m => new MeetingListItem(m)).ToList();
        var keep = selectId ?? _selectedMeetingId;
        _suppressMeetingSelection = true;
        MeetingsList.ItemsSource = items;
        MeetingsList.SelectedItem = keep is long id ? items.FirstOrDefault(i => i.Summary.Id == id) : null;
        _suppressMeetingSelection = false;
        MeetingsEmptyText.Visibility = items.Count == 0 && string.IsNullOrWhiteSpace(query)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void VaultSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!FreeTierPolicy.CanUseVaultSearch(_isPro) && !string.IsNullOrWhiteSpace(VaultSearchBox.Text))
        {
            StatusText.Text = AppStrings.StatusVaultSearchProRequired;
            return;
        }
        RefreshVaultList(VaultSearchBox.Text);
    }

    private void MeetingsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressMeetingSelection) return;
        if (MeetingsList.SelectedItem is MeetingListItem item) ShowMeeting(item.Summary);
    }

    private void ShowMeeting(MeetingSummary meeting)
    {
        _selectedMeetingId = meeting.Id;
        _activeTitle = meeting.Title;
        _currentSegments = _vault.GetMeetingSegments(meeting.Id);
        _transcriptRows = _currentSegments.Select(TranscriptRow.From).ToList();
        var pins = _transcriptRows.Where(r => r.IsPin).ToList();

        MeetingTitleText.Text = meeting.Title;
        MeetingMetaText.Text = string.Join(" · ",
            meeting.CreatedLocal,
            MeetingListItem.FormatDuration(meeting.DurationSeconds),
            MeetingListItem.FormatPinCount(pins.Count));
        TranscriptList.ItemsSource = _transcriptRows;
        HighlightsList.ItemsSource = pins;
        HighlightsTab.Text = AppStrings.Format(nameof(AppStrings.HighlightsTabFormat), pins.Count);
        MeetingTabs.SelectedItem = TranscriptTab;
        UpdateMeetingTab();

        RecordPanel.Visibility = Visibility.Collapsed;
        MeetingPanel.Visibility = Visibility.Visible;
    }

    private void MeetingTabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (_ready) UpdateMeetingTab();
    }

    private void UpdateMeetingTab()
    {
        var showHighlights = MeetingTabs.SelectedItem == HighlightsTab;
        TranscriptList.Visibility = showHighlights ? Visibility.Collapsed : Visibility.Visible;
        HighlightsList.Visibility = showHighlights ? Visibility.Visible : Visibility.Collapsed;

        string? empty = showHighlights
            ? (_transcriptRows.Any(r => r.IsPin) ? null : AppStrings.MeetingNoPins)
            : (_transcriptRows.Any(r => !r.IsPin) ? null : AppStrings.MeetingNoSpeech);
        MeetingEmptyText.Text = empty ?? string.Empty;
        MeetingEmptyText.Visibility = empty == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void HighlightsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not TranscriptRow row) return;
        MeetingTabs.SelectedItem = TranscriptTab;
        UpdateMeetingTab();
        TranscriptList.ScrollIntoView(row, ScrollIntoViewAlignment.Leading);
    }

    // ---------- Export and Pro ----------

    private async void ExportMd_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_currentSegments.Count == 0) { StatusText.Text = AppStrings.StatusNothingToExport; return; }
            var path = await PickSavePathAsync(".md", AppStrings.FileTypeMarkdown);
            if (path == null) return;
            await File.WriteAllTextAsync(path, ExportService.BuildMarkdown(_activeTitle, _currentSegments));
            StatusText.Text = AppStrings.StatusExportedMd;
        }
        catch (Exception ex) { StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusExportFailedFormat), ex.Message); }
    }

    private async void ExportDocx_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!FreeTierPolicy.CanExportDocxOrSrt(_isPro))
            {
                StatusText.Text = AppStrings.StatusDocxProRequired;
                UnlockProButton_Click(sender, e);
                return;
            }
            if (_currentSegments.Count == 0) { StatusText.Text = AppStrings.StatusNothingToExport; return; }
            var path = await PickSavePathAsync(".docx", AppStrings.FileTypeWordDocument);
            if (path == null) return;
            ExportService.WriteDocx(path, _activeTitle, _currentSegments);
            StatusText.Text = AppStrings.StatusExportedDocx;
        }
        catch (Exception ex) { StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusExportFailedFormat), ex.Message); }
    }

    private async void ExportSrt_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!FreeTierPolicy.CanExportDocxOrSrt(_isPro))
            {
                StatusText.Text = AppStrings.StatusSrtProRequired;
                UnlockProButton_Click(sender, e);
                return;
            }
            if (_currentSegments.Count == 0) { StatusText.Text = AppStrings.StatusNothingToExport; return; }
            var path = await PickSavePathAsync(".srt", AppStrings.FileTypeSubRip);
            if (path == null) return;
            await File.WriteAllTextAsync(path, ExportService.BuildSrt(_currentSegments));
            StatusText.Text = AppStrings.StatusExportedSrt;
        }
        catch (Exception ex) { StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusExportFailedFormat), ex.Message); }
    }

    private void CopyPrompt_Click(object sender, RoutedEventArgs e)
    {
        if (_currentSegments.Count == 0) { StatusText.Text = AppStrings.StatusNothingToCopy; return; }
        StatusText.Text = TryCopyToClipboard(ExportService.BuildLlmSummaryPrompt(_activeTitle, _currentSegments))
            ? AppStrings.StatusPromptCopied
            : AppStrings.StatusClipboardBusy;
    }

    private async void UnlockProButton_Click(object sender, RoutedEventArgs e)
    {
        if (_purchaseInProgress || _preparing || _state == RecorderState.Recording || _stopLock.CurrentCount == 0) return;
        if (!_license.IsConfigured)
        {
            StatusText.Text = AppStrings.StatusProUnavailable;
            return;
        }
        _purchaseInProgress = true;
        try
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            if (await _license.PurchaseProAsync(hwnd))
            {
                _isPro = true;
                ProCard.Visibility = Visibility.Collapsed;
                StatusText.Text = AppStrings.StatusProUnlocked;
            }
        }
        catch (Exception ex) { StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusPurchaseErrorFormat), ex.Message); }
        finally { _purchaseInProgress = false; }
    }

    private async Task<string?> PickSavePathAsync(string ext, string label)
    {
        var picker = new FileSavePicker
        {
            SuggestedFileName = FilenameSanitizer.Sanitize(_activeTitle, AppStrings.DefaultMeetingFilename)
        };
        picker.FileTypeChoices.Add(label, new List<string> { ext });
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    private static bool TryCopyToClipboard(string text)
    {
        try
        {
            var pkg = new DataPackage();
            pkg.SetText(text);
            Clipboard.SetContent(pkg);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
