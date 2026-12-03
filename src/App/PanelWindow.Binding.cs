using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using CoolMediaPlayer.Core;
using CoolMediaPlayer.Core.Audio;
using CoolMediaPlayer.Core.Media;
using CoolMediaPlayer.Glass;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace CoolMediaPlayer;

/// <summary>Puts media and volume state on the glass, and turns clicks into commands.</summary>
public sealed partial class PanelWindow
{
    private const string GlyphPlay = "", GlyphPause = "";
    private const string GlyphRepeatAll = "", GlyphRepeatOne = "";
    private const string GlyphLock = "", GlyphUnlock = "";

    private MediaService? _media;
    private VolumeService? _volume;
    private MediaSnapshot? _snap;
    private byte[]? _artBytes;
    private const double ArtSize = 304;

    private Color _accent = ArtColor.Neutral;
    private Border? _activeWash;   // the wash layer currently carrying the music's colour
    private double _washTarget;    // its opacity when the panel is shown
    private bool _seekDragging, _volumeDragging, _settingProgress, _settingVolume;
    private DispatcherQueueTimer _progressTimer = null!;
    private DropShadow _artShadow = null!;
    private SpriteVisual _artShadowCaster = null!;

    /// <summary>True while a slider is being dragged: the panel must not auto-hide under the pointer.</summary>
    public bool IsInteracting => _seekDragging || _volumeDragging;

    public event Action? LockRequested;

    private void InitializeBinding()
    {
        _progressTimer = DispatcherQueue.CreateTimer();
        _progressTimer.Interval = TimeSpan.FromMilliseconds(33);
        _progressTimer.Tick += (_, _) => UpdateProgress();
        ShownChanged += _ => UpdateProgressTimer();

        WireSlider(ProgressSlider, dragging => _seekDragging = dragging, OnSeekReleased);
        ProgressSlider.ValueChanged += OnProgressChanged;
        WireSlider(VolumeSlider, dragging => _volumeDragging = dragging, () => _volume?.SetVolume((float)(VolumeSlider.Value / 100), final: true));
        VolumeSlider.ValueChanged += OnVolumeChanged;

        PlayButton.Click += async (_, _) =>
        {
            if (_media is null) return;
            if (_snap is null) { await _media.LaunchSpotifyAsync(); return; }
            PlayGlyph.Glyph = PlayGlyph.Glyph == GlyphPlay ? GlyphPause : GlyphPlay; // respond now, the session confirms
            if (!await _media.TogglePlayPauseAsync())
                PlayGlyph.Glyph = _snap?.State == PlaybackState.Playing ? GlyphPause : GlyphPlay; // rejected: show the real state
        };
        PrevButton.Click += async (_, _) => { if (_media is not null) await _media.PreviousAsync(); };
        NextButton.Click += async (_, _) => { if (_media is not null) await _media.NextAsync(); };
        ShuffleButton.Click += async (_, _) => { if (_media is not null) await _media.ToggleShuffleAsync(); };
        RepeatButton.Click += async (_, _) => { if (_media is not null) await _media.CycleRepeatAsync(); };
        MuteButton.Click += (_, _) => _volume?.ToggleMute();
        LockButton.Click += (_, _) => LockRequested?.Invoke();

        foreach (var b in new[] { LockButton, LikeButton, ShuffleButton, PrevButton, PlayButton, NextButton, RepeatButton, MuteButton })
            AddPressFeedback(b);

        foreach (var wash in new[] { WashA, WashB })
            wash.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(700) };
        CreateArtShadow();
        ApplyMedia(null);
    }

    public void Attach(MediaService media, VolumeService volume)
    {
        _media = media;
        _volume = volume;
        media.SnapshotChanged += s => DispatcherQueue.TryEnqueue(() => ApplyMedia(s));
        volume.Changed += v => DispatcherQueue.TryEnqueue(() => ApplyVolume(v));
        ApplyMedia(media.Current);
        ApplyVolume(volume.State);
    }

    public void SetLocked(bool locked)
    {
        LockButton.Content = locked ? GlyphLock : GlyphUnlock;
        var label = locked ? "Sblocca il pannello" : "Blocca il pannello";
        ToolTipService.SetToolTip(LockButton, label);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(LockButton, label);
    }

    // ---------- media ----------

    private void ApplyMedia(MediaSnapshot? s)
    {
        _snap = s;
        bool has = s is not null;

        TitleText.Text = !has ? "Niente in riproduzione" : string.IsNullOrWhiteSpace(s!.Title) ? "Brano sconosciuto" : s.Title;
        ArtistText.Text = !has ? "Apri Spotify per iniziare" : s!.Artist;
        SourceText.Text = has ? SourceName(s!.SourceAppId) : "Spotify";

        bool playing = s?.State == PlaybackState.Playing;
        PlayGlyph.Glyph = playing ? GlyphPause : GlyphPlay;
        var playLabel = !has ? "Apri Spotify" : playing ? "Pausa" : "Riproduci";
        ToolTipService.SetToolTip(PlayButton, playLabel);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PlayButton, playLabel);

        PlayButton.IsEnabled = !has || s!.CanPlayPause;
        PrevButton.IsEnabled = has && s!.CanPrevious;
        NextButton.IsEnabled = has && s!.CanNext;
        ProgressSlider.IsEnabled = has && s!.CanSeek && s.Duration > TimeSpan.Zero;

        ShuffleButton.Visibility = has && s!.CanShuffle ? Visibility.Visible : Visibility.Collapsed;
        RepeatButton.Visibility = has && s!.CanRepeat ? Visibility.Visible : Visibility.Collapsed;
        RepeatButton.Content = s?.Repeat == RepeatMode.Track ? GlyphRepeatOne : GlyphRepeatAll;
        RefreshToggles();

        if (!ReferenceEquals(s?.Thumbnail, _artBytes))
            _ = LoadArtAsync(s?.Thumbnail);

        UpdateProgress();
        UpdateProgressTimer();
        UpdateSpectrumState();
        if (!IsShown) _trimmer?.Poke(); // a hidden track change decoded a cover: give the memory back later
    }

    private void RefreshToggles()
    {
        if (ShuffleButton is null) return; // theme applied before binding is wired
        SetToggle(ShuffleButton, _snap?.Shuffle == true, "Riproduzione casuale");
        SetToggle(RepeatButton, _snap?.Repeat is RepeatMode.List or RepeatMode.Track,
            _snap?.Repeat == RepeatMode.Track ? "Ripeti brano" : "Ripeti");
    }

    private void SetToggle(Button b, bool active, string label)
    {
        // Inactive: back to the style's theme brush (a stored brush would go stale on a theme switch).
        if (active) b.Foreground = new SolidColorBrush(ToggleInk(_accent));
        else b.ClearValue(Control.ForegroundProperty);
        var text = active ? $"{label}: attiva" : label;
        ToolTipService.SetToolTip(b, text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, text);
    }

    private async Task LoadArtAsync(byte[]? bytes)
    {
        _artBytes = bytes;
        if (bytes is null)
        {
            ArtImage.Source = null;
            ArtPlaceholder.Visibility = Visibility.Visible;
            ApplyAccent(ArtColor.Neutral, hasArt: false);
            return;
        }
        try
        {
            var bitmap = new BitmapImage { DecodePixelWidth = (int)(ArtSize * (Content.XamlRoot?.RasterizationScale ?? 2)) };
            using (var stream = new InMemoryRandomAccessStream())
            {
                await stream.WriteAsync(bytes.AsBuffer());
                stream.Seek(0);
                await bitmap.SetSourceAsync(stream);
            }
            var color = await ArtColor.FromImageAsync(bytes);
            if (!ReferenceEquals(bytes, _artBytes)) return; // a newer track arrived meanwhile
            ArtImage.Source = bitmap;
            ArtPlaceholder.Visibility = Visibility.Collapsed;
            ApplyAccent(color, hasArt: true);
        }
        catch (Exception ex)
        {
            Log.Warn($"Cover art could not be shown: {ex.Message}");
            if (!ReferenceEquals(bytes, _artBytes)) return; // a newer track owns the art now
            // Never leave the previous track's cover and colour on screen. _artBytes stays set so the
            // same broken thumbnail is not decoded again on every snapshot.
            ArtImage.Source = null;
            ArtPlaceholder.Visibility = Visibility.Visible;
            ApplyAccent(ArtColor.Neutral, hasArt: false);
        }
    }

    /// <summary>The colour of the music bleeds into the glass, the art's shadow and the active toggles.</summary>
    private void ApplyAccent(Color color, bool hasArt)
    {
        _accent = color;
        // Cross-fade the wash: paint the idle layer with the new colour, then swap which one carries it.
        // While the panel is hidden the new layer is painted but held dark, so the next show still blooms.
        var incoming = _activeWash == WashA ? WashB : WashA;
        var outgoing = incoming == WashA ? WashB : WashA;
        incoming.Background = WashBrush(color);
        outgoing.Opacity = 0;
        _washTarget = hasArt ? 0.75 : 0.35;
        _activeWash = incoming;
        incoming.Opacity = IsShown ? _washTarget : 0;

        var shadowColor = _compositor.CreateColorKeyFrameAnimation();
        shadowColor.InsertKeyFrame(1f, color);
        shadowColor.Duration = TimeSpan.FromMilliseconds(700);
        _artShadow.StartAnimation("Color", shadowColor);
        _artShadow.Opacity = hasArt ? 0.85f : 0f;
        _artShadowCaster.IsVisible = hasArt;

        RefreshToggles();
        RefreshPlayOrb();
        ApplySpectrumColor();
    }

    /// <summary>Repaints the wash for the current theme (dark glass is tinted by the colour, never lightened).</summary>
    private void RepaintWash()
    {
        if (_activeWash is { } w) w.Background = WashBrush(_accent);
    }

    /// <summary>
    /// The colour of the music as a glow that peaks behind the (opaque) art, not behind the text.
    /// On dark glass the colour is darkened so it tints the smoke instead of washing it toward grey.
    /// </summary>
    private RadialGradientBrush WashBrush(Color c)
    {
        if (Root.ActualTheme != ElementTheme.Light)
            c = Color.FromArgb(255, (byte)(c.R * 0.6), (byte)(c.G * 0.6), (byte)(c.B * 0.6));
        return new RadialGradientBrush
        {
            Center = new Windows.Foundation.Point(0.5, 0.4),
            GradientOrigin = new Windows.Foundation.Point(0.5, 0.4),
            RadiusX = 0.95,
            RadiusY = 0.6,
            GradientStops =
            {
                new GradientStop { Color = Color.FromArgb(0x80, c.R, c.G, c.B), Offset = 0 },
                new GradientStop { Color = Color.FromArgb(0x40, c.R, c.G, c.B), Offset = 0.6 },
                new GradientStop { Color = Color.FromArgb(0x00, c.R, c.G, c.B), Offset = 1 },
            },
        };
    }

    /// <summary>
    /// The play orb carries the album colour, deep enough that its white glyph stays readable even
    /// where the orb sits over a white window. High contrast: system button colours.
    /// </summary>
    private void RefreshPlayOrb()
    {
        if (IsHighContrast)
        {
            PlayButton.Background = new SolidColorBrush(_uiSettings.UIElementColor(UIElementType.ButtonFace));
            PlayGlyph.Foreground = new SolidColorBrush(_uiSettings.UIElementColor(UIElementType.ButtonText));
            return;
        }
        var d = Deepen(_accent, 120);
        PlayButton.Background = new SolidColorBrush(Color.FromArgb(0xE6, d.R, d.G, d.B));
        PlayGlyph.Foreground = new SolidColorBrush(Colors.White);
    }

    /// <summary>A soft, art-coloured glow under the cover; composition shadow, since XAML has no blur.</summary>
    private void CreateArtShadow()
    {
        _artShadow = _compositor.CreateDropShadow();
        _artShadow.BlurRadius = 56f;
        _artShadow.Offset = new Vector3(0, 18, 0);
        _artShadow.Opacity = 0f;
        _artShadow.Color = ArtColor.Neutral;

        var sprite = _artShadowCaster = _compositor.CreateSpriteVisual();
        sprite.Size = new Vector2((float)ArtSize - 40, (float)ArtSize - 40);
        sprite.Offset = new Vector3(20, 20, 0);
        sprite.Brush = _compositor.CreateColorBrush(Colors.Black);
        sprite.Shadow = _artShadow;
        sprite.IsVisible = false; // only behind an opaque cover; it would show through the glass placeholder
        ElementCompositionPreview.SetElementChildVisual(ArtShadowHost, sprite);
    }

    // ---------- progress ----------

    private void UpdateProgressTimer()
    {
        if (IsShown && _snap?.State == PlaybackState.Playing) _progressTimer.Start();
        else _progressTimer.Stop();
    }

    private void UpdateProgress()
    {
        var s = _snap;
        if (s is null || s.Duration <= TimeSpan.Zero)
        {
            SetProgressValue(0);
            ElapsedText.Text = "0:00";
            RemainingText.Text = "0:00";
            _shownElapsed = _shownRemaining = -1;
            return;
        }
        var position = ProgressClock.Estimate(s, DateTimeOffset.Now);
        if (!_seekDragging)
        {
            SetProgressValue(position.TotalMilliseconds / s.Duration.TotalMilliseconds * 1000);
            SetTimes(position, s.Duration);
        }
    }

    private void SetProgressValue(double v)
    {
        _settingProgress = true;
        ProgressSlider.Value = Math.Clamp(v, 0, 1000);
        _settingProgress = false;
    }

    private long _shownElapsed = -1, _shownRemaining = -1;

    /// <summary>Rewrites the times only when a displayed second changes (not 30 times a second).</summary>
    private void SetTimes(TimeSpan position, TimeSpan duration)
    {
        long elapsed = (long)Math.Max(0, position.TotalSeconds), remaining = (long)Math.Max(0, (duration - position).TotalSeconds);
        if (elapsed != _shownElapsed) { _shownElapsed = elapsed; ElapsedText.Text = Format(position); }
        if (remaining != _shownRemaining) { _shownRemaining = remaining; RemainingText.Text = "-" + Format(duration - position); }
    }

    private void OnProgressChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_settingProgress || _snap is not { } s) return;
        var target = s.Duration * (e.NewValue / 1000);
        SetTimes(target, s.Duration);
        if (!_seekDragging) Seek(target); // keyboard
    }

    private void OnSeekReleased()
    {
        if (_snap is { } s) Seek(s.Duration * (ProgressSlider.Value / 1000));
    }

    private void Seek(TimeSpan target)
    {
        if (_media is null || _snap is null) return;
        _snap = _snap with { Position = target, PositionUpdatedAt = DateTimeOffset.Now }; // hold the thumb where it was dropped
        _ = _media.SeekAsync(target);
    }

    private static string Format(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }

    // ---------- volume ----------

    private void ApplyVolume(VolumeState v)
    {
        VolumeSlider.IsEnabled = MuteButton.IsEnabled = v.Available;
        int pct = (int)Math.Round(v.Volume * 100);
        if (!_volumeDragging)
        {
            _settingVolume = true;
            VolumeSlider.Value = pct;
            _settingVolume = false;
        }
        VolumeText.Text = v.Available ? (v.Muted ? "0" : pct.ToString()) : "";
        MuteButton.Content = v.Muted || pct == 0 ? "" : pct < 34 ? "" : pct < 67 ? "" : "";
        var label = v.Muted ? "Riattiva audio" : "Disattiva audio";
        ToolTipService.SetToolTip(MuteButton, label);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(MuteButton, label);
    }

    private void OnVolumeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_settingVolume) return;
        VolumeText.Text = ((int)e.NewValue).ToString();
        _volume?.SetVolume((float)(e.NewValue / 100), final: !_volumeDragging);
    }

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        int delta = e.GetCurrentPoint(Root).Properties.MouseWheelDelta;
        if (delta == 0 || _volume is null) return;
        _volume.Step(delta > 0 ? 0.02f : -0.02f);
        e.Handled = true;
    }

    // ---------- feel ----------

    private static void WireSlider(Slider slider, Action<bool> setDragging, Action released)
    {
        slider.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => setDragging(true)), true);
        PointerEventHandler end = (_, _) => { setDragging(false); released(); };
        slider.AddHandler(UIElement.PointerReleasedEvent, end, true);
        slider.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler((_, _) => setDragging(false)), true);
    }

    /// <summary>Feedback on press, not on release: the control dips the moment it is touched.</summary>
    /// <remarks>With Windows animations off the dip is skipped; the pressed disc still answers the press.</remarks>
    private void AddPressFeedback(Button b)
    {
        b.ScaleTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(140) };
        b.SizeChanged += (_, e) => b.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
        b.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) =>
        {
            if (_uiSettings.AnimationsEnabled) b.Scale = new Vector3(0.92f, 0.92f, 1);
        }), true);
        PointerEventHandler up = (_, _) => b.Scale = Vector3.One;
        b.AddHandler(UIElement.PointerReleasedEvent, up, true);
        b.AddHandler(UIElement.PointerCaptureLostEvent, up, true);
        b.AddHandler(UIElement.PointerExitedEvent, up, true);
    }

    /// <summary>
    /// Accent as glyph colour, readable on the glass it sits on: lifted toward white on smoky glass,
    /// deepened on milky glass, and the system highlight in high contrast.
    /// </summary>
    private Color ToggleInk(Color c)
    {
        if (IsHighContrast) return _uiSettings.UIElementColor(UIElementType.Highlight);
        return Root.ActualTheme == ElementTheme.Light ? Deepen(c) : Lift(c);
    }

    private static Color Deepen(Color c, double cap = 110)
    {
        double max = Math.Max(c.R, Math.Max(c.G, c.B));
        if (max <= cap) return c;
        double k = cap / max;
        return Color.FromArgb(255, (byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));
    }

    private static Color Lift(Color c)
    {
        double max = Math.Max(c.R, Math.Max(c.G, c.B));
        if (max >= 220 || max == 0) return c;
        double k = 235 / max;
        return Color.FromArgb(255, (byte)Math.Min(255, c.R * k), (byte)Math.Min(255, c.G * k), (byte)Math.Min(255, c.B * k));
    }

    private static string SourceName(string appId)
    {
        var id = appId.ToLowerInvariant();
        if (id.Contains("spotify")) return "Spotify";
        if (id.Contains("chrome")) return "Chrome";
        if (id.Contains("msedge") || id.Contains("edge")) return "Edge";
        if (id.Contains("firefox")) return "Firefox";
        if (id.Contains("zunemusic") || id.Contains("media player")) return "Lettore multimediale";
        var name = appId.Split('!')[0];
        name = Path.GetFileNameWithoutExtension(name.Split('_')[0]);
        var dot = name.LastIndexOf('.');
        return dot >= 0 && dot < name.Length - 1 ? name[(dot + 1)..] : name;
    }
}
