using CoolMediaPlayer.Core.Edge;

namespace CoolMediaPlayer.Tests.Edge;

public class FullscreenClassifierTests
{
    private const int NotPresent = 1, Busy = 2, D3DFull = 3, Presentation = 4, AcceptsNotifications = 5, QuietTime = 6, App = 7;
    private static readonly PixelRect Monitor = new(0, 0, 1920, 1080);

    [Theory]
    // Notification state alone.
    [InlineData(D3DFull, "UnityWndClass", true)]
    [InlineData(D3DFull, "Progman", true)]         // D3D fullscreen wins even over shell classes
    [InlineData(Presentation, "PPTFrameClass", true)]
    [InlineData(Presentation, "WorkerW", true)]
    [InlineData(Busy, "Chrome_WidgetWin_1", true)] // e.g. fullscreen browser video
    [InlineData(Busy, "SDL_app", true)]
    // QUNS_BUSY false positives from the shell/desktop.
    [InlineData(Busy, "Progman", false)]
    [InlineData(Busy, "WorkerW", false)]
    [InlineData(Busy, "Shell_TrayWnd", false)]
    [InlineData(Busy, "Shell_SecondaryTrayWnd", false)]
    [InlineData(Busy, "MultitaskingViewFrame", false)]
    [InlineData(Busy, "XamlExplorerHostIslandWindow", false)]
    [InlineData(Busy, "progman", false)]           // Win32 class names are case-insensitive
    [InlineData(Busy, null, false)]                // no foreground window (focus change, Win+D)
    // Quiet states with an ordinary captioned window.
    [InlineData(NotPresent, "Notepad", false)]
    [InlineData(AcceptsNotifications, "Notepad", false)]
    [InlineData(QuietTime, "Notepad", false)]
    [InlineData(App, "Notepad", false)]
    public void NotificationState(int state, string? cls, bool expected) =>
        Assert.Equal(expected, FullscreenClassifier.IsFullscreen(state, cls, new PixelRect(100, 100, 900, 700), Monitor, foregroundHasCaption: true));

    [Theory]
    // Borderless window covering the whole monitor.
    [InlineData("UnityWndClass", 0, 0, 1920, 1080, false, true)]
    [InlineData("UnityWndClass", -1, -1, 1921, 1081, false, true)] // overshoot still covers
    [InlineData(null, 0, 0, 1920, 1080, false, true)]
    // Maximized windows have a caption (and usually overshoot by the frame) -> not fullscreen.
    [InlineData("Chrome_WidgetWin_1", -8, -8, 1928, 1040, true, false)]
    [InlineData("Chrome_WidgetWin_1", 0, 0, 1920, 1080, true, false)]
    // Captionless but not covering the monitor.
    [InlineData("UnityWndClass", 0, 0, 1920, 1032, false, false)]   // stops at the taskbar
    [InlineData("UnityWndClass", 1, 0, 1920, 1080, false, false)]
    [InlineData("UnityWndClass", 0, 0, 1919, 1080, false, false)]
    [InlineData("UnityWndClass", 0, 1, 1920, 1080, false, false)]
    // Shell/desktop windows cover the monitor without a caption but are never fullscreen.
    [InlineData("Progman", 0, 0, 1920, 1080, false, false)]
    [InlineData("WorkerW", 0, 0, 1920, 1080, false, false)]
    [InlineData("XamlExplorerHostIslandWindow", 0, 0, 1920, 1080, false, false)]
    public void BoundsFallback(string? cls, int l, int t, int r, int b, bool hasCaption, bool expected) =>
        Assert.Equal(expected, FullscreenClassifier.IsFullscreen(AcceptsNotifications, cls, new PixelRect(l, t, r, b), Monitor, hasCaption));

    [Theory]
    [InlineData(1920, 0, 3840, 1080, true)]
    [InlineData(0, 0, 1920, 1080, false)]
    public void BoundsFallback_UsesTheGivenMonitor(int l, int t, int r, int b, bool expected) =>
        Assert.Equal(expected, FullscreenClassifier.IsFullscreen(AcceptsNotifications, "UnityWndClass",
            new PixelRect(l, t, r, b), new PixelRect(1920, 0, 3840, 1080), foregroundHasCaption: false));
}
