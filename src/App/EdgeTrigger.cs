using System.Diagnostics;
using CoolMediaPlayer.Core.Edge;
using Microsoft.UI.Dispatching;
using static CoolMediaPlayer.Native.Win32;

namespace CoolMediaPlayer;

/// <summary>
/// The poll loop behind the edge reveal: samples the cursor, monitor and fullscreen state,
/// lets <see cref="EdgeRevealMachine"/> decide, and shows or hides the panel.
/// Polls fast only near the edge or while the panel is up.
/// </summary>
internal sealed class EdgeTrigger
{
    private readonly PanelWindow _panel;
    private readonly Func<bool> _isLocked;
    private readonly EdgeRevealMachine _machine;
    private readonly DispatcherQueueTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public EdgeTrigger(PanelWindow panel, Func<bool> isLocked, int dwellMs, int hideDelayMs)
    {
        _panel = panel;
        _isLocked = isLocked;
        _machine = new EdgeRevealMachine(dwellMs, hideDelayMs);
        _timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) => Tick();
    }

    public void Start() => Schedule(100);

    public void ShowManually()
    {
        _machine.NotifyShownManually(_clock.Elapsed);
        _panel.ShowPanel();
        Schedule(16);
    }

    private void Tick()
    {
        int next = 100;
        try
        {
            var input = Sample();
            switch (_machine.Update(input))
            {
                case EdgeAction.Show when !_panel.IsShown: _panel.ShowPanel(); break;
                case EdgeAction.Hide when _panel.IsShown: _panel.HidePanel(); break;
            }
            next = _machine.SuggestedPollIntervalMs(input);
        }
        catch (Exception ex)
        {
            Core.Log.Error("Edge trigger tick failed", ex);
        }
        Schedule(next);
    }

    private EdgeInput Sample()
    {
        GetCursorPos(out var cursor);
        var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        var monitor = MonitorFromPoint(cursor, MONITOR_DEFAULTTONEAREST);
        GetMonitorInfo(monitor, ref info);
        GetDpiForMonitor(monitor, 0, out uint dpi, out _);

        var mon = ToPixelRect(info.rcMonitor);
        bool shown = _panel.IsShown;
        bool locked = _isLocked() && !shown; // a panel opened from the tray stays until the cursor leaves it
        bool fullscreen = (shown || cursor.X >= mon.Right - 64) && FullscreenGuard.IsActive(mon, _panel.Hwnd);

        return new EdgeInput(
            cursor.X, cursor.Y, mon, ToPixelRect(info.rcWork),
            DpiScale: dpi > 0 ? dpi / 96.0 : 1.0,
            AnyButtonDown: AnyMouseButtonDown(),
            Locked: locked,
            FullscreenActive: fullscreen,
            PanelVisible: shown,
            PanelBounds: _panel.CardScreenRect,
            PanelHasPointerCapture: _panel.IsInteracting,
            Now: _clock.Elapsed);
    }

    private void Schedule(int ms)
    {
        _timer.Interval = TimeSpan.FromMilliseconds(ms);
        _timer.Start();
    }

    private static PixelRect ToPixelRect(RECT r) => new(r.Left, r.Top, r.Right, r.Bottom);
}
