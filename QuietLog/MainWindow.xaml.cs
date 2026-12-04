using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using QuietLog.Core.Policies;
using QuietLog.Core.Resources;
using QuietLog.Core.Services;
using QuietLog.Interop;
using QuietLog.Services;

namespace QuietLog;

public sealed partial class MainWindow : Window
{
    private readonly AudioCaptureService _audio = new();
    private readonly WhisperTranscriptionService _whisper = new();
    private readonly RecordingSessionRepository _sessions = new();
    private readonly StoreLicenseService _license = new();
    private readonly CancellationTokenSource _lifetime = new();

    private VaultDatabaseService? _vault;
    private bool _ready;
    private bool _openingVault;
    private bool _isPro;
    private bool _purchaseInProgress;
    private bool _checkingLicense;
    private bool _closeAfterDownload;
    private bool _settingShareToggle;
    private bool _hiddenFromShare;

    public MainWindow()
    {
        InitializeComponent();
        Title = AppStrings.WindowTitle;
        AutomationProperties.SetName(MeetingMenuButton, AppStrings.Get("MeetingActions"));
        AutomationProperties.SetName(RecordButton, RecordButton.Content as string ?? AppStrings.ButtonStartRecording);
        AutomationProperties.SetName(ModelPicker, ModelPicker.Header as string);
        AutomationProperties.SetName(RecoveryModelPicker, RecoveryModelPicker.Header as string);
        AutomationProperties.SetName(MeLevel, AppStrings.Get("MicrophoneSourceLabel"));
        AutomationProperties.SetName(RemoteLevel, AppStrings.Get("SystemAudioSourceLabel"));
        WindowSizeHelper.ApplyStartupSize(AppWindow, WindowHandle, 1240, 820, 760, 560);

        AppWindow.Closing += (_, e) =>
        {
            if (_state is RecorderState.Recording or RecorderState.Transcribing)
            {
                StatusText.Text = AppStrings.StatusFinishBeforeClosing;
                e.Cancel = true;
            }
            else if (_preparing || _purchaseInProgress || _recoveryBusy)
            {
                e.Cancel = true;
            }
            else if (_downloadCts != null)
            {
                e.Cancel = true;
                _closeAfterDownload = true;
                _downloadCts.Cancel();
            }
        };

        _audio.CaptureInterrupted += () => DispatcherQueue.TryEnqueue(() =>
        {
            if (_state == RecorderState.Recording) _ = StopAndTranscribeAsync(interrupted: true);
        });

        _timer.Tick += Timer_Tick;
        _meterTimer.Tick += MeterTimer_Tick;
        LivePinsList.ItemsSource = _livePinRows;
        MeetingsList.ItemsSource = _vaultItems;
        Closed += (_, _) =>
        {
            _lifetime.Cancel();
            _timer.Stop();
            _meterTimer.Stop();
            _audio.Dispose();
            _sessions.Dispose();
        };

        SelectDownloadedModel();
        _ready = true;
        ApplyRecorderState();
        UpdatePlanControls();
        _ = InitializeStateAsync();
    }

    private nint WindowHandle => WinRT.Interop.WindowNative.GetWindowHandle(this);

    private void WorkspaceRoot_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var layoutWidth = e.NewSize.Width;
        if (layoutWidth <= 0) return;
        var compact = layoutWidth < 1000;
        var railWidth = compact ? 210 : 264;
        var inset = compact ? 22 : 42;
        LibraryColumn.Width = new GridLength(railWidth);
        LibraryPane.Padding = compact ? new Thickness(12, 16, 12, 16) : new Thickness(18, 22, 18, 22);
        RecorderContent.Width = Math.Clamp(layoutWidth - railWidth, 0, 780);
        RecorderContent.Padding = new Thickness(inset, compact ? 24 : 34, inset, 24);
        MeetingPanel.Padding = new Thickness(inset, compact ? 24 : 34, inset, 10);
        RecordHeading.FontSize = compact ? 29 : 34;
        MeetingTitleText.FontSize = compact ? 27 : 34;
    }

    private async Task InitializeStateAsync()
    {
        await OpenVaultAsync();
        if (_lifetime.IsCancellationRequested) return;
        await RefreshRecoveryAsync(offerRecovery: true);
        if (!_lifetime.IsCancellationRequested) await RefreshLicenseAsync();
    }

    private async Task OpenVaultAsync()
    {
        if (_openingVault || _vault != null) return;
        _openingVault = true;
        VaultRetryButton.Visibility = Visibility.Collapsed;
        try
        {
            var vault = await Task.Run(() => new VaultDatabaseService());
            if (_lifetime.IsCancellationRequested) return;
            _vault = vault;
            MeetingsEmptyText.Visibility = Visibility.Collapsed;
            UpdatePlanControls();
            await RefreshVaultListAsync();
        }
        catch (Exception ex)
        {
            if (_lifetime.IsCancellationRequested) return;
            VaultRetryButton.Visibility = Visibility.Visible;
            MeetingsEmptyText.Text = AppStrings.Get("VaultOpenFailed");
            MeetingsEmptyText.Visibility = Visibility.Visible;
            StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusStartupWarningFormat), ex.Message);
        }
        finally
        {
            _openingVault = false;
            if (!_lifetime.IsCancellationRequested) ApplyRecorderState();
        }
    }

    private async void VaultRetry_Click(object sender, RoutedEventArgs e)
    {
        await OpenVaultAsync();
        if (_vault != null) await RefreshRecoveryAsync(offerRecovery: true);
    }

    private async Task RefreshLicenseAsync(bool indicateResult = false)
    {
        if (!_license.IsConfigured || _checkingLicense || _purchaseInProgress) return;
        _checkingLicense = true;
        UpdatePlanControls();
        try
        {
            var isPro = await _license.IsProUnlockedAsync(WindowHandle);
            if (_lifetime.IsCancellationRequested) return;
            _isPro = isPro;
            UpdatePlanControls();
            if (indicateResult) StatusText.Text = _isPro ? AppStrings.StatusProUnlocked : AppStrings.Get("LicenseNotFound");
        }
        catch (Exception ex)
        {
            if (!_lifetime.IsCancellationRequested)
                StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusPurchaseErrorFormat), ex.Message);
        }
        finally
        {
            _checkingLicense = false;
            if (!_lifetime.IsCancellationRequested) UpdatePlanControls();
        }
    }

    private async void RestorePro_Click(object sender, RoutedEventArgs e) => await RefreshLicenseAsync(indicateResult: true);

    private void UpdatePlanControls()
    {
        ProCard.Visibility = _license.IsConfigured && !_isPro ? Visibility.Visible : Visibility.Collapsed;
        RestoreProButton.IsEnabled = UnlockProButton.IsEnabled = !_checkingLicense && !_purchaseInProgress;
        VaultSearchBox.IsEnabled = _vault != null && FreeTierPolicy.CanUseVaultSearch(_isPro);
        VaultSearchHint.Visibility = _license.IsConfigured && !_isPro ? Visibility.Visible : Visibility.Collapsed;
        VaultSearchHint.Text = AppStrings.StatusVaultSearchProRequired;
        VaultSearchBox.PlaceholderText = AppStrings.Get("VaultSearchPlaceholder");
    }

    private async void UnlockProButton_Click(object sender, RoutedEventArgs e)
    {
        if (_purchaseInProgress || _checkingLicense || _preparing || _state is RecorderState.Recording or RecorderState.Transcribing) return;
        if (!_license.IsConfigured)
        {
            StatusText.Text = AppStrings.StatusProUnavailable;
            return;
        }

        _purchaseInProgress = true;
        UpdatePlanControls();
        try
        {
            if (await _license.IsProUnlockedAsync(WindowHandle) || await _license.PurchaseProAsync(WindowHandle))
            {
                _isPro = true;
                UpdatePlanControls();
                StatusText.Text = AppStrings.StatusProUnlocked;
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusPurchaseErrorFormat), ex.Message);
        }
        finally
        {
            _purchaseInProgress = false;
            UpdatePlanControls();
        }
    }

    private void HideFromShareToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_ready || _settingShareToggle) return;
        if (WindowPrivacyHelper.SetHiddenFromScreenShare(WindowHandle, HideFromShareToggle.IsOn))
        {
            _hiddenFromShare = HideFromShareToggle.IsOn;
            return;
        }

        _settingShareToggle = true;
        HideFromShareToggle.IsOn = _hiddenFromShare;
        _settingShareToggle = false;
        StatusText.Text = AppStrings.Get("ScreenShareSettingFailed");
    }

    private static Visibility When(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
