using System;
using System.Threading.Tasks;
using Windows.Media.Capture;

namespace QuietLog.Services;

public enum MicrophoneAccess
{
    Allowed,
    Denied,
    NoMicrophone
}

/// <summary>
/// Asks Windows for microphone access before capture starts. For a packaged app, Windows shows its
/// own permission prompt the first time; after that it answers from the user's privacy settings.
/// WASAPI capture alone never shows the prompt, it just fails with E_ACCESSDENIED.
/// </summary>
public static class MicrophoneAccessService
{
    private const int E_ACCESSDENIED = unchecked((int)0x80070005);
    private const int MF_E_NO_CAPTURE_DEVICES_AVAILABLE = unchecked((int)0xC00DABE0);
    private const int E_NOTFOUND = unchecked((int)0x80070490);

    public const string SettingsUri = "ms-settings:privacy-microphone";

    public static async Task<MicrophoneAccess> RequestAsync()
    {
        try
        {
            using var capture = new MediaCapture();
            await capture.InitializeAsync(new MediaCaptureInitializationSettings
            {
                StreamingCaptureMode = StreamingCaptureMode.Audio
            });
            return MicrophoneAccess.Allowed;
        }
        catch (Exception ex) when (IsAccessDenied(ex))
        {
            return MicrophoneAccess.Denied;
        }
        catch (Exception ex) when (IsNoMicrophone(ex))
        {
            return MicrophoneAccess.NoMicrophone;
        }
    }

    public static bool IsAccessDenied(Exception ex)
        => ex is UnauthorizedAccessException || ex.HResult == E_ACCESSDENIED;

    public static bool IsNoMicrophone(Exception ex)
        => ex.HResult is MF_E_NO_CAPTURE_DEVICES_AVAILABLE or E_NOTFOUND;
}
