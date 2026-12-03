namespace CoolMediaPlayer.Core.Edge;

/// <summary>Decides whether a fullscreen app/game/presentation owns the screen, so the edge panel stays out of the way.</summary>
public static class FullscreenClassifier
{
    // SHQueryUserNotificationState values.
    private const int QunsBusy = 2;
    private const int QunsRunningD3DFullScreen = 3;
    private const int QunsPresentationMode = 4;

    /// <summary>Desktop/shell windows that can make QUNS_BUSY report a false positive.</summary>
    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
        "MultitaskingViewFrame", "XamlExplorerHostIslandWindow",
    };

    /// <param name="notificationState">Raw SHQueryUserNotificationState result.</param>
    /// <param name="foregroundClassName">Class of the foreground window; null if there is none.</param>
    /// <param name="foregroundHasCaption">Whether the foreground window has WS_CAPTION (maximized windows do).</param>
    public static bool IsFullscreen(int notificationState, string? foregroundClassName, PixelRect foregroundBounds,
        PixelRect monitor, bool foregroundHasCaption)
    {
        if (notificationState is QunsRunningD3DFullScreen or QunsPresentationMode)
            return true;

        var isShell = foregroundClassName is not null && ShellClasses.Contains(foregroundClassName);
        if (isShell)
            return false;
        // No foreground window (focus change, Win+D, last window closed) is a shell moment too.
        if (notificationState == QunsBusy && foregroundClassName is not null)
            return true;

        return !foregroundHasCaption
            && foregroundBounds.Left <= monitor.Left
            && foregroundBounds.Top <= monitor.Top
            && foregroundBounds.Right >= monitor.Right
            && foregroundBounds.Bottom >= monitor.Bottom;
    }
}
