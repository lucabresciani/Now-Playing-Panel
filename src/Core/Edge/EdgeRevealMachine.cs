namespace NowPlayingPanel.Core.Edge;

/// <summary>
/// Decides when the right-edge panel should reveal or hide, from polled cursor/system state.
/// Pure logic, no Win32. Not thread-safe: call every member from the same poll loop.
/// </summary>
public sealed class EdgeRevealMachine(int dwellMs = 200, int hideDelayMs = 400)
{
    /// <summary>After a manual (tray) show, auto-hide waits for the cursor to enter the panel, or this long.</summary>
    internal static readonly TimeSpan ManualGrace = TimeSpan.FromSeconds(4);

    private readonly TimeSpan _dwell = TimeSpan.FromMilliseconds(dwellMs);
    private readonly TimeSpan _hideDelay = TimeSpan.FromMilliseconds(hideDelayMs);

    private TimeSpan? _zoneSince;     // cursor continuously in the trigger zone (panel hidden) since
    private TimeSpan? _outsideSince;  // cursor continuously outside the panel (panel visible) since
    private TimeSpan? _manualSince;   // manual show still waiting for the cursor to enter the panel
    private bool _wasVisible;
    private bool _wasFullscreen;

    /// <summary>
    /// Feeds one poll sample and returns what the App should do now. Actions are level-triggered requests,
    /// not one-shot events: until <see cref="EdgeInput.PanelVisible"/> reflects them, the same Show/Hide can be
    /// returned again on later samples (Hide on every sample while locked). The App must treat a Show while
    /// showing/visible and a Hide while hiding/hidden as no-ops (e.g. not restart an animation).
    /// </summary>
    public EdgeAction Update(in EdgeInput input)
    {
        if (_wasVisible && !input.PanelVisible)
            _manualSince = null; // hidden by someone else: a stale manual grace must not leak into the next show
        _wasVisible = input.PanelVisible;

        // Fullscreen hides only when it starts, so a manual show over an already-fullscreen app sticks.
        var fullscreenStarted = input.FullscreenActive && !_wasFullscreen;
        _wasFullscreen = input.FullscreenActive;

        return input.PanelVisible ? UpdateVisible(input, fullscreenStarted) : UpdateHidden(input);
    }

    /// <summary>
    /// The panel was opened from the tray: don't auto-hide until the cursor has entered the panel once,
    /// or <see cref="ManualGrace"/> passed without it entering.
    /// </summary>
    public void NotifyShownManually(TimeSpan now)
    {
        _manualSince = now;
        _wasVisible = false; // only a hide seen after this show may drop the grace, not one already in flight
        _outsideSince = null;
        _zoneSince = null;
    }

    /// <summary>16 ms near the right edge or while the panel is visible, 100 ms normally, 250 ms when fullscreen or locked.</summary>
    public int SuggestedPollIntervalMs(in EdgeInput input)
    {
        if (input.FullscreenActive || input.Locked)
            return 250;
        if (input.PanelVisible || input.CursorX >= input.Monitor.Right - Scale(50, input.DpiScale))
            return 16;
        return 100;
    }

    private EdgeAction UpdateHidden(in EdgeInput input)
    {
        _outsideSince = null;

        if (input.Locked || input.FullscreenActive || input.AnyButtonDown || !InTriggerZone(input))
        {
            _zoneSince = null;
            return EdgeAction.None;
        }

        _zoneSince ??= input.Now;
        if (input.Now - _zoneSince.Value < _dwell)
            return EdgeAction.None;

        _zoneSince = null;
        return EdgeAction.Show;
    }

    private EdgeAction UpdateVisible(in EdgeInput input, bool fullscreenStarted)
    {
        _zoneSince = null;

        if (input.Locked || fullscreenStarted)
            return Hide();

        var inside = InTriggerZone(input)
            || input.PanelBounds.Inflate(Scale(8, input.DpiScale)).Contains(input.CursorX, input.CursorY);

        if (inside)
        {
            _outsideSince = null;
            _manualSince = null;
            return EdgeAction.None;
        }

        // Mid-press or mid-drag (e.g. volume slider) never hides; the delay restarts after release.
        if (input.AnyButtonDown || input.PanelHasPointerCapture)
        {
            _outsideSince = null;
            return EdgeAction.None;
        }

        _outsideSince ??= input.Now;

        if (_manualSince is { } manual && input.Now - manual < ManualGrace)
            return EdgeAction.None;

        return input.Now - _outsideSince.Value >= _hideDelay ? Hide() : EdgeAction.None;
    }

    private EdgeAction Hide()
    {
        _outsideSince = null;
        _manualSince = null;
        return EdgeAction.Hide;
    }

    /// <summary>
    /// Last (or second-to-last) pixel column of the monitor, vertically inside the work area (so not on
    /// the taskbar) and below the top corner where a maximized window's close button lives.
    /// </summary>
    internal static bool InTriggerZone(in EdgeInput input)
    {
        int x = input.CursorX, y = input.CursorY;
        return x >= input.Monitor.Right - 2
            && x < input.Monitor.Right
            && y >= input.WorkArea.Top
            && y < input.WorkArea.Bottom
            && y >= input.Monitor.Top + Scale(40, input.DpiScale);
    }

    internal static int Scale(int px, double dpiScale) =>
        (int)Math.Round(px * dpiScale, MidpointRounding.AwayFromZero);
}
