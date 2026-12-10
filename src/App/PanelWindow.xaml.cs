using System.Numerics;
using NowPlayingPanel.Core.Edge;
using NowPlayingPanel.Glass;
using NowPlayingPanel.Native;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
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

    /// <summary>How long the fillets take to grow into the screen edge once the sheet has docked.</summary>
    private const double DockMs = 160;
    private double _fillet;                 // current fillet radius in DIPs: 0 while the sheet moves, Flare when docked
    /// <summary>When the show spring is visibly at rest (within ~3 DIP of the edge): the fillets start growing then.</summary>
    private const double SettleMs = 380;
    private DispatcherQueueTimer? _dockTimer;
    private int _dockedFor = -1;            // the show transition the fillets have grown for
    private double _placedScale;            // physical pixels per panel DIP at the last placement (0: not placed yet)
    private int _placedWidth;
    private double _placedFit = 1;           // the fit factor at the last placement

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
        // Every size that depends on the fillet room comes from here, not from the XAML.
        Card.Height = Shape.Height;
        Backdrop.Margin = Body.Margin = new Thickness(0, Flare, 0, Flare);
        SpecularBrush.StartPoint = new Windows.Foundation.Point(0, Flare);
        SpecularBrush.EndPoint = new Windows.Foundation.Point(0, Flare + CardHeight);
        // Brushes on the silhouette map in absolute coordinates over the body: a relative brush would follow the
        // geometry's bounds, which grow with the fillets, and the light would drift as they dock.
        RimBrush.StartPoint = new Windows.Foundation.Point(0, Flare);
        RimBrush.EndPoint = new Windows.Foundation.Point(CardWidth, Flare + CardHeight);
        SetFillet(0);

        InitializeBinding();
        InitializeSpectrum();
        Root.Loaded += (_, _) => Root.XamlRoot.Changed += OnXamlRootChanged;
        OutputMenu.Opened += (_, _) => TrackPopups(true);
        OutputMenu.Closed += (_, _) => TrackPopups(false);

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
        int token = ++_transition;
        Undock();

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
            SetFillet(Flare);
            if (_activeWash is not null) _activeWash.Opacity = _washTarget;
            return;
        }
        // Sheet spring, starting from wherever the card is now (so it is interruptible). Critically damped: the glass
        // is joined to the screen edge, and any overshoot would pull it away from the edge for a moment.
        // As it comes to rest the fillets grow into the edge. The batch only completes once the spring is within a
        // hair of its target, about half a second after the eye sees it stop, so a timer matched to the visible
        // settle starts the fillets and the batch is only the fallback.
        var arrival = _compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        Card.StartAnimation(CreateSpring(Vector3.Zero, damping: 1f, periodMs: 55));
        arrival.End();
        arrival.Completed += (_, _) => DispatcherQueue.TryEnqueue(() => Dock(token));
        var settle = DispatcherQueue.CreateTimer();
        settle.Interval = TimeSpan.FromMilliseconds(SettleMs);
        settle.IsRepeating = false;
        settle.Tick += (_, _) => Dock(token);
        settle.Start();

        // Signature: the colour of the music blooms in behind the arriving glass (700 ms opacity transition).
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
        // The fillets are fixed to the screen edge, so a sliding sheet leaves without them; a fading one keeps them
        // until it is gone.
        if (_uiSettings.AnimationsEnabled) Undock();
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
            Undock();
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

    /// <summary>
    /// Grows the fillets from 0 to <see cref="Flare"/> once the sheet has come to rest against the edge. They cannot
    /// travel with the sheet: their curve is cut by the window region, which stays put while the sheet slides.
    /// </summary>
    private void Dock(int token)
    {
        if (token != _transition || !IsShown || _dockedFor == token) return;
        _dockedFor = token;
        _dockTimer?.Stop();
        long start = Environment.TickCount64;
        var timer = _dockTimer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(15);
        timer.Tick += (_, _) =>
        {
            if (token != _transition || !IsShown) { timer.Stop(); return; }
            double p = Math.Min(1, (Environment.TickCount64 - start) / DockMs);
            SetFillet(Flare * (1 - Math.Pow(1 - p, 3))); // ease-out: they meet the edge quickly, then settle
            if (p >= 1) timer.Stop();
        };
        timer.Start();
    }

    private void Undock()
    {
        _dockTimer?.Stop();
        _dockedFor = -1;
        if (_fillet != 0) SetFillet(0);
    }

    /// <summary>Redraws the silhouette with fillets of radius <paramref name="fillet"/> DIPs and recuts the window to it.</summary>
    private void SetFillet(double fillet)
    {
        _fillet = fillet;
        foreach (var layer in new[] { SolidPlate, WashA, WashB, Specular }) layer.Data = Shape.Fill(fillet);
        OuterLine.Data = Shape.Stroke(0.5, fillet);    // 1 DIP line just inside the edge
        Rim.Data = Shape.Stroke(1 + 1.25 / 2, fillet); // 1.25 DIP rim, 1 DIP in
        // The glass under each fillet: a square of side `fillet` against the body and the screen edge.
        FlareTop.Width = FlareTop.Height = FlareBottom.Width = FlareBottom.Height = fillet;
        FlareTop.Margin = new Thickness(0, Flare - fillet, 0, 0);
        FlareBottom.Margin = new Thickness(0, 0, 0, Flare - fillet);
        ApplyRegion();
    }

    private void PlaceAtRightEdge()
    {
        GetCursorPos(out var cursor);
        var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        var monitor = MonitorFromPoint(cursor, MONITOR_DEFAULTTONEAREST);
        GetMonitorInfo(monitor, ref info);
        GetDpiForMonitor(monitor, 0, out uint dpi, out _);

        double scale = (dpi > 0 ? dpi : 96) / 96.0;
        var work = info.rcWork;

        // On a work area too short for the panel the whole panel scales down rather than covering the taskbar:
        // the window shrinks and the Viewbox around the card follows it.
        double fit = FitForTests ?? Math.Min(1, (work.Bottom - work.Top) / scale / Shape.Height);
        double s = scale * fit; // physical pixels per panel DIP

        int w = (int)Math.Ceiling((Margin + CardWidth) * s);
        int h = (int)Math.Ceiling(Shape.Height * s);
        int x = work.Right - w;
        if (OffscreenForTests) x += 20000; // soak tests render "shown" without covering the user's screen
        int y = work.Top + Math.Max(0, (work.Bottom - work.Top - h) / 2);

        AppWindow.MoveAndResize(new RectInt32(x, y, w, h));
        (_placedScale, _placedWidth, _placedFit) = (s, w, fit);
        ApplyRegion();
        // The body plus the room for its fillets: hovering a fillet keeps the panel open.
        CardScreenRect = new PixelRect(x + (int)Math.Round(Margin * s), y, x + w, y + h);
    }

    /// <summary>Test hook (NPP_FIT): force the small-screen scale factor, e.g. 0.8.</summary>
    private static readonly double? FitForTests =
        double.TryParse(Environment.GetEnvironmentVariable("NPP_FIT"), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var fit) && fit is > 0.3 and <= 1 ? fit : null;

    /// <summary>
    /// Cuts the window to the glass: the body's rectangle plus, once docked, the square under each fillet minus the
    /// quarter disc that is not glass. The system blur only takes rectangles with circular corners, so the fillets'
    /// concave curve has to come from here; and the empty margins around the glass let clicks through to the app below.
    /// A region edge is not anti-aliased; the outer line and the rim are drawn over the fillet curves.
    /// </summary>
    private void ApplyRegion()
    {
        if (_placedScale <= 0) return;
        double s = _placedScale;
        int w = _placedWidth, left = (int)Math.Round(Margin * s);
        int top = (int)Math.Round(Flare * s), bottom = (int)Math.Round((Flare + CardHeight) * s);
        int f = (int)Math.Round(_fillet * s);

        var region = CreateRectRgn(left, top, w, bottom);
        if (f > 0)
        {
            foreach (var (y0, y1, cy) in new[] { (top - f, top, top - f), (bottom, bottom + f, bottom + f) })
            {
                var square = CreateRectRgn(w - f, y0, w, y1);
                var bite = CreateEllipticRgn(w - 2 * f, cy - f, w, cy + f); // centred (w - f, cy), radius f
                CombineRgn(square, square, bite, RGN_DIFF);
                CombineRgn(region, region, square, RGN_OR);
                DeleteObject(bite);
                DeleteObject(square);
            }
        }
        // An open menu is laid out anywhere in the window, including the margins the region cuts away: keep it whole.
        if (Root.XamlRoot is { } xamlRoot)
        {
            double k = xamlRoot.RasterizationScale;
            foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot))
            {
                if (popup.Child is not FrameworkElement child || child.ActualWidth <= 0) continue;
                var r = child.TransformToVisual(null).TransformBounds(new Windows.Foundation.Rect(0, 0, child.ActualWidth, child.ActualHeight));
                var box = CreateRectRgn((int)Math.Floor(r.Left * k), (int)Math.Floor(r.Top * k), (int)Math.Ceiling(r.Right * k), (int)Math.Ceiling(r.Bottom * k));
                CombineRgn(region, region, box, RGN_OR);
                DeleteObject(box);
            }
        }
        if (SetWindowRgn(Hwnd, region, true) == 0) DeleteObject(region); // on success the window owns it
    }

    /// <summary>Recuts the region around the open menus now and whenever they change size (their items load late).</summary>
    private void TrackPopups(bool open)
    {
        if (Root.XamlRoot is not { } xamlRoot) return;
        foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot))
        {
            if (popup.Child is not FrameworkElement child) continue;
            child.SizeChanged -= OnPopupSizeChanged;
            if (open) child.SizeChanged += OnPopupSizeChanged;
        }
        // Opened fires before the menu's first layout; Closed before it leaves the tree. Recut once both settle.
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, ApplyRegion);
    }

    private void OnPopupSizeChanged(object sender, SizeChangedEventArgs e) => ApplyRegion();

    /// <summary>
    /// A scaling change while the panel is open resizes the window under it; place it again so the window, the region
    /// and the hover rectangle follow (they are otherwise only placed when the panel opens).
    /// </summary>
    private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        double scale = sender.RasterizationScale * _placedFit;
        if (_placedScale == 0 || Math.Abs(scale - _placedScale) < 0.001 || !AppWindow.IsVisible) return;
        PlaceAtRightEdge();
    }
}
