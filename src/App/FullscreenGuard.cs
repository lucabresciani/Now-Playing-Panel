using NowPlayingPanel.Core.Edge;
using static NowPlayingPanel.Native.Win32;

namespace NowPlayingPanel;

/// <summary>Samples the foreground window and shell state; <see cref="FullscreenClassifier"/> makes the call.</summary>
internal static class FullscreenGuard
{
    public static bool IsActive(PixelRect monitor, nint ownWindow)
    {
        SHQueryUserNotificationState(out int state);
        var fg = GetForegroundWindow();
        if (fg == ownWindow) return false;

        PixelRect bounds = default;
        if (fg != 0)
        {
            if (DwmGetWindowAttribute(fg, DWMWA_EXTENDED_FRAME_BOUNDS, out var r, System.Runtime.InteropServices.Marshal.SizeOf<RECT>()) != 0)
                GetWindowRect(fg, out r);
            bounds = new PixelRect(r.Left, r.Top, r.Right, r.Bottom);
        }
        bool hasCaption = fg != 0 && ((long)GetWindowLongPtr(fg, GWL_STYLE) & WS_CAPTION) == WS_CAPTION;
        return FullscreenClassifier.IsFullscreen(state, ClassNameOf(fg), bounds, monitor, hasCaption);
    }
}
