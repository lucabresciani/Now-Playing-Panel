using CoolMediaPlayer.Core;
using static CoolMediaPlayer.Native.Win32;

namespace CoolMediaPlayer.Native;

/// <summary>
/// Turns a WinUI window into a chrome-less, non-activating tool surface:
/// no taskbar button, no Alt+Tab entry, no DWM border/corners/animations,
/// and clicks never take focus away from the app the user is working in.
/// </summary>
internal sealed class PanelHwnd
{
    private readonly nint _hwnd;
    private readonly SUBCLASSPROC _subclass; // kept alive for the lifetime of the window

    public PanelHwnd(nint hwnd)
    {
        _hwnd = hwnd;
        _subclass = SubclassProc;

        // Plain popup: no caption, no (invisible) resize frame that DWM would outline.
        long style = (long)GetWindowLongPtr(hwnd, GWL_STYLE);
        SetWindowLongPtr(hwnd, GWL_STYLE, (nint)(WS_POPUP | WS_CLIPCHILDREN | (style & WS_VISIBLE)));

        var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        ex = (nint)(((long)ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE) & ~WS_EX_APPWINDOW);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, ex);

        ApplyFrameAttributes();

        if (!SetWindowSubclass(hwnd, _subclass, 1, 0))
            Log.Warn("SetWindowSubclass failed; the panel may take focus when clicked");

        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    /// <summary>No DWM corners, border or open/close animations: the XAML card is the only shape.</summary>
    public void ApplyFrameAttributes()
    {
        int corner = DWMWCP_DONOTROUND;
        DwmSetWindowAttribute(_hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
        uint border = DWMWA_COLOR_NONE;
        DwmSetWindowAttribute(_hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(uint));
        int noTransitions = 1;
        DwmSetWindowAttribute(_hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref noTransitions, sizeof(int));
    }

    public uint Dpi => GetDpiForWindow(_hwnd) is var d and > 0 ? d : 96;

    public void BringToTop() =>
        SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);

    private nint SubclassProc(nint hWnd, uint msg, nint wParam, nint lParam, nuint id, nuint data) =>
        msg == WM_MOUSEACTIVATE ? MA_NOACTIVATE : DefSubclassProc(hWnd, msg, wParam, lParam);
}
