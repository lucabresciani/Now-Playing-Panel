using CoolMediaPlayer.Core.Audio;
using CoolMediaPlayer.Core.Media;
using CoolMediaPlayer.Glass;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace CoolMediaPlayer;

/// <summary>
/// The live spectrum haloing the cover. It runs only while it can be seen: panel shown, music playing,
/// Windows animations on, no High Contrast. Otherwise the audio capture is closed and the frame callback
/// unhooked, so a hidden panel spends nothing on it.
/// </summary>
public sealed partial class PanelWindow
{
    private const int SpectrumBands = 30;
    private const int SpectrumBars = 112; // about one every 11 DIP around the cover: their glows overlap into one soft halo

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
        _spectrum = new SpectrumView(_compositor, SpectrumHost, SpectrumBands, SpectrumBars,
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
    /// The album colour for the beams, inked for the theme like the active toggles (lifted on smoke, deepened on
    /// milky glass) so a dark or pale cover still reads. No text sits under the halo, so the foot can be strong.
    /// </summary>
    private void ApplySpectrumColor()
    {
        if (_spectrum is null) return;
        _spectrum.SetColor(ToggleInk(_accent), 0xFF); // full colour at the foot; the view keeps the beams faint over their glow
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
