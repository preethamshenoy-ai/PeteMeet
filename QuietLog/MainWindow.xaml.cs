using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using QuietLog.Core.Models;
using QuietLog.Core.Policies;
using QuietLog.Core.Resources;
using QuietLog.Core.Services;
using QuietLog.Core.Utilities;
using QuietLog.Interop;
using QuietLog.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;

namespace QuietLog;

public sealed partial class MainWindow : Window
{
    private readonly AudioCaptureService _audio = new();
    private readonly WhisperTranscriptionService _whisper = new();
    private readonly VaultDatabaseService _vault = new();
    private readonly StoreLicenseService _license = new();
    private readonly GlobalHotkeyManager _hotkeys;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly SemaphoreSlim _stopLock = new(1, 1);

    private bool _isPro;
    private string? _activeSessionDir;
    private DateTime _sessionStartUtc;
    private string _activeTitle = AppStrings.UntitledMeeting;
    private string _recordingTitle = AppStrings.UntitledMeeting;
    private List<TranscriptSegment> _currentSegments = new();
    private readonly List<TranscriptSegment> _livePins = new();

    public MainWindow()
    {
        InitializeComponent();
        Title = AppStrings.WindowTitle;
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WindowPrivacyHelper.SetHiddenFromScreenShare(hwnd, hidden: true);

        _hotkeys = new GlobalHotkeyManager(hwnd);
        _hotkeys.HotkeyPressed += OnGlobalHotkey;

        _timer.Tick += Timer_Tick;
        Closed += (_, _) => { _timer.Stop(); _hotkeys.Dispose(); _audio.Dispose(); _stopLock.Dispose(); };

        _ = InitializeStateAsync();
    }

    private async Task InitializeStateAsync()
    {
        try
        {
            _isPro = await _license.IsProUnlockedAsync();
            if (_isPro) UnlockProButton.Visibility = Visibility.Collapsed;
            RefreshVaultList();
        }
        catch (Exception ex)
        {
            StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusStartupWarningFormat), ex.Message);
        }
    }

    private void OnGlobalHotkey(int hotkeyId)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (hotkeyId == GlobalHotkeyManager.HotkeyToggleRecord) RecordButton_Click(this, new RoutedEventArgs());
            else if (hotkeyId == GlobalHotkeyManager.HotkeyPinDecision) AddLivePin(AppStrings.TagDecision);
            else if (hotkeyId == GlobalHotkeyManager.HotkeyPinAction) AddLivePin(AppStrings.TagAction);
        });
    }

    private void Timer_Tick(object? sender, object e)
    {
        var elapsed = DateTime.UtcNow - _sessionStartUtc;
        var elapsedStr = elapsed.ToString(@"mm\:ss", CultureInfo.InvariantCulture);
        if (FreeTierPolicy.ShouldShowLimitWarning(_isPro, elapsed))
        {
            StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusRecordingLimitWarningFormat), elapsedStr);
        }
        else
        {
            StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusRecordingActiveFormat), elapsedStr);
        }

        if (FreeTierPolicy.ShouldStopRecording(_isPro, elapsed))
        {
            StatusText.Text = AppStrings.StatusFreeLimitReached;
            _ = StopAndTranscribeAsync();
        }
    }

    private async void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!_audio.IsRecording)
            {
                _livePins.Clear();
                _sessionStartUtc = DateTime.UtcNow;
                _recordingTitle = AppStrings.Format(
                    nameof(AppStrings.DefaultMeetingTitleFormat),
                    _sessionStartUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
                _activeTitle = _recordingTitle;
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                _activeSessionDir = Path.Combine(appData, "QuietLog", "Sessions", _sessionStartUtc.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture));

                _audio.StartSession(_activeSessionDir);
                _timer.Start();
                RecordButton.Content = AppStrings.ButtonStopAndTranscribe;
                StatusText.Text = AppStrings.StatusRecordingOffline;
                return;
            }

            await StopAndTranscribeAsync();
        }
        catch (Exception ex)
        {
            RecordButton.IsEnabled = true;
            StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusAudioErrorFormat), ex.Message);
        }
    }

    private async Task StopAndTranscribeAsync()
    {
        if (!await _stopLock.WaitAsync(0)) return;
        try
        {
            if (!_audio.IsRecording) return;
            _timer.Stop();
            RecordButton.IsEnabled = false;
            StatusText.Text = AppStrings.StatusPreparingWhisper;

            var sessionDir = _activeSessionDir!;
            var recordingTitle = _recordingTitle;
            var (remote16k, me16k) = await Task.Run(() => _audio.StopAndResample(sessionDir));
            var durationSec = (int)(DateTime.UtcNow - _sessionStartUtc).TotalSeconds;

            var profile = ModelPicker.SelectedIndex switch
            {
                0 => LocalModelProfile.FastTiny,
                2 => LocalModelProfile.AccurateSmall,
                _ => LocalModelProfile.BalancedBase
            };

            var progress = new Progress<string>(msg => StatusText.Text = msg);
            var modelPath = await _whisper.EnsureModelAsync(profile, progress);

            StatusText.Text = AppStrings.StatusTranscribing;
            var remoteSegs = remote16k != null
                ? await _whisper.TranscribeWavAsync(remote16k, AppStrings.SpeakerRemote, modelPath)
                : new List<TranscriptSegment>();
            var meSegs = me16k != null
                ? await _whisper.TranscribeWavAsync(me16k, AppStrings.SpeakerMe, modelPath)
                : new List<TranscriptSegment>();

            _activeTitle = recordingTitle;
            _currentSegments = FreeTierPolicy.MergeChronologically(_livePins, remoteSegs, meSegs);
            _vault.SaveMeeting(_activeTitle, durationSec, _currentSegments);
            TranscriptBox.Text = ExportService.BuildMarkdown(_activeTitle, _currentSegments);
            RefreshVaultList();

            StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusSavedLocallyFormat), _currentSegments.Count);
        }
        catch (Exception ex)
        {
            StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusTranscriptionFailedFormat), ex.Message);
        }
        finally
        {
            RecordButton.Content = AppStrings.ButtonStartRecording;
            RecordButton.IsEnabled = true;
            _stopLock.Release();
        }
    }

    private void AddLivePin(string tag)
    {
        var elapsed = _audio.IsRecording ? DateTime.UtcNow - _sessionStartUtc : TimeSpan.Zero;
        var elapsedStr = elapsed.ToString(@"mm\:ss", CultureInfo.InvariantCulture);
        _livePins.Add(new TranscriptSegment(
            elapsed,
            elapsed,
            AppStrings.SpeakerPin,
            AppStrings.Format(nameof(AppStrings.PinMarkedTextFormat), tag, elapsedStr),
            tag));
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

    private void RefreshVaultList(string? query = null)
        => MeetingsList.ItemsSource = _vault.ListRecentMeetings(query);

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
        if (MeetingsList.SelectedItem is not MeetingSummary item) return;
        _activeTitle = item.Title;
        _currentSegments = _vault.GetMeetingSegments(item.Id);
        TranscriptBox.Text = ExportService.BuildMarkdown(_activeTitle, _currentSegments);
    }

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
            if (!FreeTierPolicy.CanExportDocxOrSrt(_isPro)) { StatusText.Text = AppStrings.StatusDocxProRequired; return; }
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
            if (!FreeTierPolicy.CanExportDocxOrSrt(_isPro)) { StatusText.Text = AppStrings.StatusSrtProRequired; return; }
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
        try
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            if (await _license.PurchaseProAsync(hwnd))
            {
                _isPro = true;
                UnlockProButton.Visibility = Visibility.Collapsed;
                StatusText.Text = AppStrings.StatusProUnlocked;
            }
        }
        catch (Exception ex) { StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusPurchaseErrorFormat), ex.Message); }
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
