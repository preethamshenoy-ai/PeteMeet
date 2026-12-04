using System;
using System.Runtime.InteropServices;

namespace QuietLog.Interop;

public sealed class GlobalHotkeyManager : IDisposable
{
    public const int HotkeyToggleRecord = 9001;
    public const int HotkeyPinDecision = 9002;
    public const int HotkeyPinAction = 9003;

    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint WM_HOTKEY = 0x0312;

    private const uint VK_R = 0x52;
    private const uint VK_D = 0x44;
    private const uint VK_A = 0x41;

    private delegate IntPtr SubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, UIntPtr uIdSubclass, IntPtr dwRefData);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, UIntPtr uIdSubclass, IntPtr dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, UIntPtr uIdSubclass);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

    private readonly IntPtr _hWnd;
    private readonly SubclassProc _proc;
    private bool _disposed;

    public event Action<int>? HotkeyPressed;

    public GlobalHotkeyManager(IntPtr hWnd)
    {
        _hWnd = hWnd;
        _proc = WindowProc;
        SetWindowSubclass(_hWnd, _proc, (UIntPtr)1, IntPtr.Zero);

        RegisterHotKey(_hWnd, HotkeyToggleRecord, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, VK_R);
        RegisterHotKey(_hWnd, HotkeyPinDecision, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, VK_D);
        RegisterHotKey(_hWnd, HotkeyPinAction, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, VK_A);
    }

    private IntPtr WindowProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, UIntPtr uIdSubclass, IntPtr dwRefData)
    {
        if (uMsg == WM_HOTKEY)
        {
            HotkeyPressed?.Invoke(wParam.ToInt32());
        }
        return DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnregisterHotKey(_hWnd, HotkeyToggleRecord);
        UnregisterHotKey(_hWnd, HotkeyPinDecision);
        UnregisterHotKey(_hWnd, HotkeyPinAction);
        RemoveWindowSubclass(_hWnd, _proc, (UIntPtr)1);
    }
}
