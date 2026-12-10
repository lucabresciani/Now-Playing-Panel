using System.Numerics;
using NowPlayingPanel.Core.Edge;
using NowPlayingPanel.Glass;
using NowPlayingPanel.Native;
using Microsoft.UI.Composition;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.UI.ViewManagement;
using static NowPlayingPanel.Native.Win32;

namespace NowPlayingPanel;

/// <summary>
/// The edge panel window. The OS window never moves while shown: it is parked flush against the right
/// edge of the work area and the glass inside it slides in and out on a spring, so the screen edge
/// itself clips the glass as it emerges. Data binding lives in PanelWindow.Binding.cs.
/// </summary>
public sealed partial class PanelWindow : Window
{
    /// <summary>Body size, its corner radius, the fillet where it meets the screen edge, and the free margin on its left.</summary>
    public const double CardWidth = 360, CardHeight = 624, CornerRadius = 28, Flare = 20, Margin = 8;

    private static readonly PanelShape Shape = new(CardWidth, CardHeight, CornerRadius, Flare);

    private readonly PanelHwnd _hwnd;
    private readonly Compositor _compositor;
    private readonly UISettings _uiSettings = new();
    private int _transition; // bumps on every show/hide so stale completions are ignored
    // With Windows animations off the panel cross-fades in place instead of sliding.
    private readonly ScalarTransition _fade = new() { Duration = TimeSpan.FromMilliseconds(200) };

    /// <summary>True from the moment a show starts until a hide starts.</summary>
    public bool IsShown { get; private set; }

    public nint Hwnd { get; }

    /// <summary>The card's rectangle on screen (physical pixels) once settled.</summary>
    public PixelRect CardScreenRect { get; private set; }

    public event Action<bool>? ShownChanged;

    public PanelWindow()
    {
        InitializeComponent();

        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.SetBorderAndTitleBar(false, false);
            p.IsResizable = p.IsMinimizable = p.IsMaximizable = false;
            p.IsAlwaysOnTop = true;
        }
        AppWindow.IsShownInSwitchers = false;

        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        _hwnd = new PanelHwnd(Hwnd);
        _compositor = CompositionTarget.GetCompositorForCurrentThread();
        Card.Translation = Offscreen;
        Card.Opacity = 0;
        foreach (var layer in new[] { SolidPlate, WashA, WashB, Specular }) layer.Data = Shape.Fill();
        OuterLine.Data = Shape.Stroke(0.5);    // 1 DIP line just inside the edge
        Rim.Data = Shape.Stroke(1 + 1.25 / 2); // 1.25 DIP rim, 1 DIP in

        InitializeBinding();
        InitializeSpectrum();

        ApplyTheme();
        _uiSettings.ColorValuesChanged += (_, _) => DispatcherQueue.TryEnqueue(ApplyTheme);
        _uiSettings.AdvancedEffectsEnabledChanged += (_, _) => DispatcherQueue.TryEnqueue(ApplyTheme);
        // Toggling high contrast also raises ColorValuesChanged, so ApplyTheme covers it.
    }

    private static bool IsHighContrast => IsHighContrastOn();

    /// <summary>
    /// Follows the Windows light/dark setting live, for both the XAML brushes and the glass.
    /// High contrast drops every decorative light layer onto a solid system plate; with transparency
    /// effects off the glass becomes a solid plate too, but keeps the colour of the music.
    /// </summary>
    private void ApplyTheme()
    {
        bool dark = _uiSettings.GetColorValue(UIColorType.Background).R < 128;
        Root.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
        GlassBackdrop.IsDark = GlassFlareTop.IsDark = GlassFlareBottom.IsDark = dark;

        bool hc = IsHighContrast;
        SolidPlate.Visibility = hc || !_uiSettings.AdvancedEffectsEnabled ? Visibility.Visible : Visibility.Collapsed;
        var decor = hc ? Visibility.Collapsed : Visibility.Visible;
        WashA.Visibility = WashB.Visibility = Specular.Visibility = Rim.Visibility = ArtShadowHost.Visibility = decor;
        RepaintWash();
        RefreshToggles();
        RefreshPlayOrb();
        ApplySpectrumColor();
        UpdateSpectrumState();
    }

    /// <summary>
    /// WinUI only routes clicks to an island that has been activated at least once; a window that has
    /// only ever been shown with WS_EX_NOACTIVATE gets hover but every press is cancelled. So at startup
    /// the (still invisible) window is activated once, hidden, and the foreground handed straight back.
    /// </summary>
    public void PrimeInput()
    {
        var previous = GetForegroundWindow();
        PlaceAtRightEdge(); // card is offscreen and transparent: nothing visible flashes
        Activate();
        FocusSink.Focus(FocusState.Programmatic); // no focus rectangle left on the first button
        AppWindow.Hide();
        if (previous != 0 && previous != Hwnd) SetForegroundWindow(previous);
    }

    /// <summary>Test hook (NPP_OFFSCREEN): place the window outside every monitor.</summary>
    private static readonly bool OffscreenForTests = Environment.GetEnvironmentVariable("NPP_OFFSCREEN") == "1";

    private static Vector3 Offscreen => new((float)(CardWidth + 8), 0, 0);

    public void ShowPanel()
    {
        if (IsShown) return;
        IsShown = true;
        ++_transition;

        if (!AppWindow.IsVisible)
        {
            PlaceAtRightEdge();
            AppWindow.Show(false); // never Activate(): focus stays with the user's app
            _hwnd.ApplyFrameAttributes(); // Show can restore the DWM border; strip it again
        }
        _hwnd.BringToTop();
        // A solid sheet sliding out of the edge does not fade: the screen edge alone reveals it.
        Card.OpacityTransition = _uiSettings.AnimationsEnabled ? null : _fade;
        Card.Opacity = 1;
        ShownChanged?.Invoke(true);

        if (!_uiSettings.AnimationsEnabled)
        {
            Card.Translation = Vector3.Zero;
            if (_activeWash is not null) _activeWash.Opacity = _washTarget;
            return;
        }
        // Sheet spring, starting from wherever the card is now (so it is interruptible). Critically damped: the glass
        // is joined to the screen edge, and any overshoot would pull it away from the edge for a moment.
        Card.StartAnimation(CreateSpring(Vector3.Zero, damping: 1f, periodMs: 55));

        // Signature: the colour of the music blooms in behind the arriving glass (700 ms opacity transition).
        int token = _transition;
        var bloom = DispatcherQueue.CreateTimer();
        bloom.Interval = TimeSpan.FromMilliseconds(90);
        bloom.IsRepeating = false;
        bloom.Tick += (_, _) =>
        {
            if (token == _transition && IsShown && _activeWash is not null) _activeWash.Opacity = _washTarget;
        };
        bloom.Start();
    }

    public void HidePanel()
    {
        if (!IsShown) return;
        IsShown = false;
        int token = ++_transition;
        ShownChanged?.Invoke(false);

        if (_uiSettings.AnimationsEnabled)
            Card.StartAnimation(CreateSpring(Offscreen, damping: 1f, periodMs: 40)); // back into the edge it came from
        else
        {
            Card.OpacityTransition = _fade;
            Card.Opacity = 0;
        }

        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(_uiSettings.AnimationsEnabled ? 420 : 220);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            if (token != _transition) return; // re-shown mid-flight
            AppWindow.Hide();
            Card.OpacityTransition = null;
            Card.Opacity = 0;
            Card.Translation = Offscreen;
            if (_activeWash is not null) _activeWash.Opacity = 0; // fades out unseen, ready to bloom again
        };
        timer.Start();
    }

    private Vector3NaturalMotionAnimation CreateSpring(Vector3 to, float damping, int periodMs)
    {
        var spring = _compositor.CreateSpringVector3Animation();
        spring.Target = "Translation";
        spring.FinalValue = to;
        spring.DampingRatio = damping;
        spring.Period = TimeSpan.FromMilliseconds(periodMs);
        return spring;
    }

    private void PlaceAtRightEdge()
    {
        GetCursorPos(out var cursor);
        var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        var monitor = MonitorFromPoint(cursor, MONITOR_DEFAULTTONEAREST);
        GetMonitorInfo(monitor, ref info);
        GetDpiForMonitor(monitor, 0, out uint dpi, out _);

        double scale = (dpi > 0 ? dpi : 96) / 96.0;
        int w = (int)Math.Ceiling((Margin + CardWidth) * scale);
        int h = (int)Math.Ceiling(Shape.Height * scale);
        var work = info.rcWork;
        int x = work.Right - w;
        if (OffscreenForTests) x += 20000; // soak tests render "shown" without covering the user's screen
        int y = work.Top + Math.Max(0, (work.Bottom - work.Top - h) / 2);

        AppWindow.MoveAndResize(new RectInt32(x, y, w, h));
        ApplyShapeRegion(w, scale);
        int m = (int)Math.Round(Margin * scale), f = (int)Math.Round(Flare * scale);
        CardScreenRect = new PixelRect(x + m, y + f, x + w, y + f + (int)Math.Round(CardHeight * scale));
    }

    /// <summary>
    /// Cuts the concave curve of the two fillets out of the window. The system blur only takes rectangles with
    /// circular corners, so the glass under each fillet is a square and the window region removes the quarter disc
    /// that is not glass. A region edge is not anti-aliased; the outer line and the rim are drawn over it.
    /// </summary>
    private void ApplyShapeRegion(int w, double scale)
    {
        int fr = (int)Math.Round(Flare * scale), cx = w - fr, bottom = (int)Math.Round(Shape.Height * scale);
        var region = CreateRectRgn(0, 0, w, bottom);
        foreach (int cy in new[] { 0, bottom })
        {
            var bite = CreateEllipticRgn(cx - fr, cy - fr, cx + fr + 1, cy + fr + 1);
            CombineRgn(region, region, bite, RGN_DIFF);
            DeleteObject(bite);
        }
        if (SetWindowRgn(Hwnd, region, true) == 0) DeleteObject(region); // on success the window owns it
    }
}
