using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace CoolMediaPlayer.Core.Audio;

/// <summary>
/// Listens to the music (WASAPI loopback, read-only: it never changes what is heard) and feeds a
/// <see cref="SpectrumAnalyzer"/>. It prefers the playing app alone (process loopback: Spotify's audio only, so
/// notification sounds don't move the bars) and falls back to everything the default output plays when that
/// app can't be found or stays silent. Meant to run only while the visualizer is on screen: <see cref="Stop"/>
/// releases the audio client, so a hidden panel costs no CPU and no capture buffers.
/// Start/Stop may be called from any thread in any order; the work is serialized on the thread pool (MTA).
/// </summary>
public sealed class SpectrumCapture : IDisposable
{
    private const int Rate = 48000, Channels = 2;
    private static readonly TimeSpan SilentFallbackAfter = TimeSpan.FromSeconds(2);

    private readonly int _bands;
    private readonly Lock _lock = new();
    private Task _chain = Task.CompletedTask;
    private bool _wanted, _disposed;
    private string? _sourceAppId;

    // Touched only inside the serialized chain (the analyzer is also read by the UI thread).
    private WasapiRecorder? _recorder;
    private string? _openFor;          // app id the running recorder was opened for (null = system-wide)
    private bool _forceSystemWide;     // the app's own stream stayed silent: use the whole output
    private long _openedAt, _lastSound;
    private volatile SpectrumAnalyzer? _analyzer;

    public SpectrumCapture(int bands) => _bands = bands;

    /// <summary>The analyzer for the running capture, or null while stopped. Read it on the UI thread per frame.</summary>
    public SpectrumAnalyzer? Analyzer => _analyzer;

    /// <summary>Starts (or retargets) the capture on the app behind <paramref name="sourceAppId"/> (GSMTC app id).</summary>
    public void Start(string? sourceAppId) => Enqueue(true, sourceAppId);

    public void Stop() => Enqueue(false, null);

    /// <summary>Call about once a second while running: switches to system-wide capture if the app's stream is silent.</summary>
    public void CheckSilence() => Enqueue(null, null, checkOnly: true);

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
        }
        Enqueue(false, null, force: true);
        try { _chain.Wait(TimeSpan.FromSeconds(2)); } catch { /* best effort on exit */ }
    }

    private void Enqueue(bool? wanted, string? sourceAppId, bool force = false, bool checkOnly = false)
    {
        lock (_lock)
        {
            if (_disposed && !force) return;
            if (wanted is { } w)
            {
                _wanted = w;
                if (w) _sourceAppId = sourceAppId;
            }
            _chain = _chain.ContinueWith(_ => ApplyAsync(checkOnly), CancellationToken.None,
                TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
        }
    }

    /// <summary>Brings the capture in line with the latest wish; extra queued calls collapse into no-ops.</summary>
    private async Task ApplyAsync(bool checkOnly)
    {
        bool wanted; string? source;
        lock (_lock) { wanted = _wanted && !_disposed; source = _sourceAppId; }
        try
        {
            if (!wanted) { Close(); _forceSystemWide = false; return; }

            if (checkOnly)
            {
                // Playing, yet the app's own stream has been silent since it opened: it is probably not the
                // process that renders the audio. Listen to the whole output instead.
                if (_recorder is not null && _openFor is not null && Volatile.Read(ref _lastSound) == 0
                    && Elapsed(_openedAt) > SilentFallbackAfter)
                {
                    Log.Info($"Spectrum: no audio from '{_openFor}', using the whole output");
                    _forceSystemWide = true;
                    Close();
                    await OpenAsync(null).ConfigureAwait(false);
                }
                return;
            }

            string? target = _forceSystemWide ? null : source;
            if (_recorder is not null && _openFor == target) return;
            Close();
            await OpenAsync(target).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Warn($"Spectrum capture failed ({ex.GetType().Name}: {ex.Message})");
            SafeClose();
        }
    }

    private async Task OpenAsync(string? appId)
    {
        WasapiRecorder recorder;
        uint? pid = appId is null ? null : SourceProcess.Find(appId);
        if (pid is { } id)
        {
            recorder = await new WasapiRecorderBuilder()
                .WithProcessLoopback(id, ProcessLoopbackMode.IncludeTargetProcessTree)
                .WithFormat(WaveFormat.CreateIeeeFloatWaveFormat(Rate, Channels))
                .BuildAsync().ConfigureAwait(false);
        }
        else
        {
            appId = null;
            recorder = new WasapiRecorderBuilder().WithLoopbackCapture().Build(); // default render device
        }

        var format = recorder.WaveFormat;
        bool isFloat = format.BitsPerSample == 32 &&
            (format.Encoding == WaveFormatEncoding.IeeeFloat || format.Encoding == WaveFormatEncoding.Extensible);
        bool isPcm16 = format.BitsPerSample == 16;
        if (!isFloat && !isPcm16)
        {
            Log.Warn($"Spectrum: unsupported capture format {format}");
            recorder.Dispose();
            return;
        }

        var analyzer = new SpectrumAnalyzer(_bands, format.SampleRate);
        int channels = format.Channels;
        recorder.DataAvailable += (buffer, flags, _, _) =>
        {
            long now = NowTicks();
            if ((flags & AudioClientBufferFlags.Silent) != 0 || buffer.IsEmpty) return; // silence: the analyzer decays on its own
            if (isFloat)
            {
                var samples = MemoryMarshal.Cast<byte, float>(buffer);
                analyzer.AddSamples(samples, channels, now);
                if (Volatile.Read(ref _lastSound) == 0 && HasSound(samples)) Volatile.Write(ref _lastSound, now);
            }
            else
            {
                var samples = MemoryMarshal.Cast<byte, short>(buffer);
                analyzer.AddSamples(samples, channels, now);
                if (Volatile.Read(ref _lastSound) == 0) Volatile.Write(ref _lastSound, now);
            }
        };
        recorder.RecordingStopped += (_, e) =>
        {
            if (e.Exception is null) return;
            Log.Warn($"Spectrum capture stopped: {e.Exception.Message}");
            // Typically the output device changed: reopen (on the new default) if still wanted.
            lock (_lock)
            {
                _chain = _chain.ContinueWith(_ => { SafeClose(); return ApplyAsync(false); }, CancellationToken.None,
                    TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
            }
        };

        Volatile.Write(ref _lastSound, 0);
        _openedAt = NowTicks();
        recorder.StartRecording();
        _recorder = recorder;
        _openFor = appId;
        _analyzer = analyzer;
    }

    private static bool HasSound(ReadOnlySpan<float> samples)
    {
        foreach (var s in samples)
            if (s > 1e-4f || s < -1e-4f) return true;
        return false;
    }

    private void Close()
    {
        var recorder = _recorder;
        _recorder = null;
        _openFor = null;
        _analyzer = null;
        if (recorder is null) return;
        try { recorder.StopRecording(); } catch { /* already stopped */ }
        recorder.Dispose();
    }

    private void SafeClose()
    {
        try { Close(); } catch { /* the device is gone; nothing left to release */ }
    }

    private static TimeSpan Elapsed(long since) => TimeSpan.FromTicks(NowTicks() - since);

    /// <summary>Ticks on the same clock the UI uses for <see cref="SpectrumAnalyzer.Compute"/>.</summary>
    public static long NowTicks() => (long)(Stopwatch.GetTimestamp() * TickScale);

    private static readonly double TickScale = (double)TimeSpan.TicksPerSecond / Stopwatch.Frequency;
}

/// <summary>Finds the process behind a media session's app id, for per-app audio capture.</summary>
internal static class SourceProcess
{
    /// <summary>
    /// "SpotifyAB.SpotifyMusic_…!Spotify" (Store) or "Spotify.exe" → the Spotify process; "Chrome" → chrome;
    /// "MSEdge" → msedge. Among several processes of that name (Chromium/CEF apps), the oldest one is the root
    /// of the tree, and the capture includes its children.
    /// </summary>
    public static uint? Find(string appId)
    {
        var name = ProcessNameFor(appId);
        if (name is null) return null;
        Process[] all = [];
        try
        {
            all = Process.GetProcessesByName(name);
            Process? root = null;
            DateTime oldest = DateTime.MaxValue;
            foreach (var p in all)
            {
                try
                {
                    var started = p.StartTime;
                    if (started < oldest) { oldest = started; root = p; }
                }
                catch { /* elevated or exited: skip */ }
            }
            return root is null ? null : (uint)root.Id;
        }
        catch
        {
            return null;
        }
        finally
        {
            foreach (var p in all) p.Dispose();
        }
    }

    internal static string? ProcessNameFor(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return null;
        var id = appId.Trim();
        if (id.Contains("spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
        if (id.Contains("msedge", StringComparison.OrdinalIgnoreCase)) return "msedge";
        if (id.Contains("chrome", StringComparison.OrdinalIgnoreCase)) return "chrome";
        if (id.Contains("firefox", StringComparison.OrdinalIgnoreCase)) return "firefox";
        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return Path.GetFileNameWithoutExtension(id);
        return null; // other packaged apps: no reliable mapping; use the whole output
    }
}
