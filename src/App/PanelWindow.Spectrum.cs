using CoolMediaPlayer.Core.Audio;
using CoolMediaPlayer.Core.Media;
using CoolMediaPlayer.Glass;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace CoolMediaPlayer;

/// <summary>
/// The live spectrum: layered waves around the cover, which steps back while they run. It runs only while it can be seen: panel shown, music playing,
/// Windows animations on, no High Contrast. Otherwise the audio capture is closed and the frame callback
/// unhooked, so a hidden panel spends nothing on it.
/// </summary>
public sealed partial class PanelWindow
{
    private const int SpectrumBands = 30;
    private const int SpectrumPoints = 240; // bars per wave around the cover: they overlap into one filled shape

    private readonly SpectrumCapture _spectrumCapture = new(SpectrumBands);
    private readonly SpectrumSmoother _smoother = new(SpectrumBands);
    private readonly float[] _bandTargets = new float[SpectrumBands];
    private SpectrumView? _spectrum;
    private MemoryTrimmer? _trimmer;
    private bool _spectrumOn, _renderHooked;
    private long _lastFrameTicks, _offSince, _lastSilenceCheck;
    private string? _spectrumSource;

    private void InitializeSpectrum()
    {
        _spectrum = new SpectrumView(_compositor, SpectrumHost, [ArtShadowHost, ArtFrame], SpectrumBands, SpectrumPoints,
                                     (float)ArtFrame.CornerRadius.TopLeft);
        ShownChanged += _ => UpdateSpectrumState();
        _trimmer = new MemoryTrimmer(DispatcherQueue, () => IsShown);
        ShownChanged += shown => { if (shown) _trimmer.Cancel(); else _trimmer.Poke(); };
        Closed += (_, _) => _spectrumCapture.Dispose();
    }

    /// <summary>Starts or stops the visualizer to match what is on screen. Cheap; call on any relevant change.</summary>
    private void UpdateSpectrumState()
    {
        if (_spectrum is null) return;
        bool on = IsShown && _snap?.State == PlaybackState.Playing
                  && _uiSettings.AnimationsEnabled && !IsHighContrast;
        if (on && _snap?.SourceAppId != _spectrumSource)
        {
            _spectrumSource = _snap?.SourceAppId;
            if (_spectrumOn) _spectrumCapture.Start(_spectrumSource); // the music moved to another app: follow it
        }
        if (on == _spectrumOn) return;
        _spectrumOn = on;

        if (on)
        {
            _spectrumCapture.Start(_spectrumSource);
            _smoother.Reset();
            HookFrames(true);
            _spectrum.FadeTo(true);
        }
        else
        {
            _spectrumCapture.Stop(); // releases the audio client now; the bars fall and fade over the next frames
            _offSince = SpectrumCapture.NowTicks();
            _spectrum.FadeTo(false); // also on hide: the beams fade with the glass sliding away
        }
    }

    /// <summary>
    /// The waves' palette, back to front, from the album colour: two vivid neighbours of its hue behind, the colour
    /// itself, and in front white on dark glass (deep ink on light glass). A grey cover gets a ladder of greys.
    /// </summary>
    private void ApplySpectrumColor()
    {
        if (_spectrum is null) return;
        bool light = Root.ActualTheme == ElementTheme.Light;
        var (h, s, _) = ToHsv(_accent);
        Color[] palette;
        if (s < 0.12)
        {
            palette = light
                ? [Color.FromArgb(255, 0xC4, 0xC4, 0xCA), Color.FromArgb(255, 0x8E, 0x8E, 0x96), Color.FromArgb(255, 0x55, 0x55, 0x5C), Color.FromArgb(240, 0x1A, 0x1A, 0x1F)]
                : [Color.FromArgb(255, 0x4A, 0x4A, 0x52), Color.FromArgb(255, 0x80, 0x80, 0x88), Color.FromArgb(255, 0xB8, 0xB8, 0xC0), Color.FromArgb(242, 255, 255, 255)];
        }
        else
        {
            double vivid = Math.Max(s, 0.7);
            palette = light
                ? [FromHsv(h - 40, vivid * 0.6, 0.95), FromHsv(h + 35, vivid * 0.8, 0.85), FromHsv(h, vivid, 0.7), Deepen(_accent, 70)]
                : [FromHsv(h - 40, vivid, 0.62), FromHsv(h + 35, vivid, 0.85), FromHsv(h, vivid, 0.98), Color.FromArgb(242, 255, 255, 255)];
        }
        _spectrum.SetColors(palette);
    }

    private static (double H, double S, double V) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = d == 0 ? 0 : max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        return ((h + 360) % 360, max == 0 ? 0 : d / max, max);
    }

    private static Color FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        s = Math.Clamp(s, 0, 1); v = Math.Clamp(v, 0, 1);
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        (double r, double g, double b) = (int)(h / 60) switch
        {
            0 => (c, x, 0.0), 1 => (x, c, 0.0), 2 => (0.0, c, x), 3 => (0.0, x, c), 4 => (x, 0.0, c), _ => (c, 0.0, x),
        };
        return Color.FromArgb(255, (byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    private void HookFrames(bool hook)
    {
        if (hook == _renderHooked) return;
        _renderHooked = hook;
        _lastFrameTicks = 0;
        if (hook) CompositionTarget.Rendering += OnSpectrumFrame;
        else CompositionTarget.Rendering -= OnSpectrumFrame;
    }

    private void OnSpectrumFrame(object? sender, object e)
    {
        long now = SpectrumCapture.NowTicks();
        double dt = _lastFrameTicks == 0 ? 1 / 60.0 : TimeSpan.FromTicks(now - _lastFrameTicks).TotalSeconds;
        if (dt < 1 / 75.0) return; // ~60 fps is plenty for this; skip extra frames on 120/144 Hz screens
        _lastFrameTicks = now;

        if (_spectrumCapture.Analyzer is { } analyzer) analyzer.Compute(_bandTargets, now);
        else Array.Clear(_bandTargets);
        if (_spectrumOn && now - _lastSilenceCheck > TimeSpan.TicksPerSecond)
        {
            _lastSilenceCheck = now;
            _spectrumCapture.CheckSilence(); // falls back to the whole output if the app's own stream is mute
        }
        _smoother.Update(_bandTargets, dt);
        _spectrum!.Update(_smoother.Values);

        // Once off, keep drawing only until the bars have fallen and faded, then stop the frame callback.
        if (!_spectrumOn && TimeSpan.FromTicks(now - _offSince).TotalMilliseconds > 400)
        {
            HookFrames(false);
            _smoother.Reset();
        }
    }
}
