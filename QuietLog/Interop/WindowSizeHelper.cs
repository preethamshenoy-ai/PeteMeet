using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Windows.Graphics;

namespace QuietLog.Interop;

public static class WindowSizeHelper
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    /// <summary>
    /// Opens the window at the given size in effective pixels, centred and limited to the work area
    /// of its display, and stops it from being resized below the given minimum.
    /// </summary>
    public static void ApplyStartupSize(AppWindow appWindow, IntPtr hWnd, int width, int height, int minWidth, int minHeight)
    {
        var dpi = GetDpiForWindow(hWnd);
        var scale = dpi == 0 ? 1.0 : dpi / 96.0;
        var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary).WorkArea;

        int w = Math.Min((int)(width * scale), area.Width);
        int h = Math.Min((int)(height * scale), area.Height);
        appWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));

        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = Math.Min((int)(minWidth * scale), area.Width);
            presenter.PreferredMinimumHeight = Math.Min((int)(minHeight * scale), area.Height);
        }
    }
}
