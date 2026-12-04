namespace NowPlayingPanel.Core.Edge;

/// <summary>
/// One poll sample fed to <see cref="EdgeRevealMachine"/>. All coordinates are physical pixels;
/// <see cref="Monitor"/>/<see cref="WorkArea"/> are those of the monitor under the cursor.
/// <see cref="Now"/> is a monotonic timestamp (e.g. Stopwatch elapsed).
/// </summary>
public readonly record struct EdgeInput(
    int CursorX,
    int CursorY,
    PixelRect Monitor,
    PixelRect WorkArea,
    double DpiScale,
    bool AnyButtonDown,
    bool Locked,
    bool FullscreenActive,
    bool PanelVisible,
    PixelRect PanelBounds,
    bool PanelHasPointerCapture,
    TimeSpan Now);

public enum EdgeAction { None, Show, Hide }
