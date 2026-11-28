using System;
using System.Runtime.InteropServices;

namespace QuietLog.Interop;

public static class WindowPrivacyHelper
{
    private const uint WDA_NONE = 0x00000000;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    public static bool SetHiddenFromScreenShare(IntPtr hWnd, bool hidden)
        => SetWindowDisplayAffinity(hWnd, hidden ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);
}
