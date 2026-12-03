using NAudio.CoreAudioApi;

namespace CoolMediaPlayer.Core.Audio;

/// <summary>
/// Reads and controls the system master volume of the default render (multimedia) endpoint and
/// follows default-device changes. All Core Audio work runs on a private MTA thread, so every public
/// member is safe to call from the STA UI thread.
/// </summary>
public sealed class VolumeService : IDisposable
{
    private static readonly VolumeState Unavailable = new(0, false, false, null);

    private readonly Queue<Action> work = new(); // also the lock for thread/stopping
    private readonly VolumeWriteGate gate = new(() => Environment.TickCount64);
    private readonly Lock stateLock = new();
    private VolumeState state;
    private Thread? thread;
    private bool stopping;

    // Touched only on the worker thread.
    private MMDeviceEnumerator? enumerator;
    private MMDeviceNotificationClient? deviceEvents;
    private MMDevice? device;
    private AudioEndpointVolume? endpoint;
    private AudioEndpointVolumeNotificationDelegate? volumeHandler;
    private int generation;

    public VolumeState State { get { lock (stateLock) return state; } }

    /// <summary>
    /// Raised when the volume, mute state or device changes from any source (keyboard keys, the Windows
    /// flyout, other apps, this service). Raised on a background thread: marshal to the UI thread.
    /// Echoes of our own in-flight slider writes are suppressed so a drag never jumps back.
    /// </summary>
    public event Action<VolumeState>? Changed;

    /// <summary>Starts the worker and waits briefly for the first device read, so <see cref="State"/> is populated.</summary>
    public void Start()
    {
        var ready = new ManualResetEventSlim();
        lock (work)
        {
            if (thread is not null || stopping) return;
            thread = new Thread(Run) { IsBackground = true, Name = "CoolMediaPlayer.Volume" };
            thread.SetApartmentState(ApartmentState.MTA);
            work.Enqueue(ready.Set); // runs right after the initial bind
            thread.Start();
        }
        if (!ready.Wait(TimeSpan.FromSeconds(2)))
            Log.Warn("Volume service did not initialise within 2s");
    }

    /// <summary>Sets the master volume (clamped to 0..1), throttled to ~60 Hz; <paramref name="final"/> writes immediately. Unmutes when raising above 0.</summary>
    public void SetVolume(float scalar01, bool final = false)
    {
        if (float.IsNaN(scalar01)) return;
        var value = Math.Clamp(scalar01, 0f, 1f);
        Post(() => SetVolumeCore(value, final));
    }

    /// <summary>Nudges the master volume by <paramref name="delta"/> (e.g. +0.05 / -0.02) and writes immediately.</summary>
    public void Step(float delta)
    {
        if (float.IsNaN(delta)) return;
        Post(() => SetVolumeCore(Math.Clamp((gate.Pending ?? State.Volume) + delta, 0f, 1f), final: true));
    }

    public void ToggleMute() => Post(() =>
    {
        if (endpoint is null) return;
        var current = State;
        try
        {
            endpoint.Mute = !current.Muted;
        }
        catch (Exception ex)
        {
            Log.Warn($"Toggling mute failed, re-binding: {ex.Message}");
            Bind(force: true);
            return;
        }
        Publish(current with { Muted = !current.Muted }, raise: true);
    });

    public void Dispose()
    {
        Thread? t;
        lock (work)
        {
            if (stopping) return;
            stopping = true;
            t = thread;
            Monitor.PulseAll(work);
        }
        if (t is not null && t != Thread.CurrentThread)
            t.Join(TimeSpan.FromSeconds(2));
    }

    private void Post(Action action)
    {
        lock (work)
        {
            if (stopping) return;
            work.Enqueue(action);
            Monitor.Pulse(work);
        }
    }

    private void Run()
    {
        Safe(Init);
        while (true)
        {
            Action? next = null;
            lock (work)
            {
                while (!stopping && work.Count == 0)
                {
                    var wait = gate.MillisecondsUntilDue();
                    if (wait == 0) break;
                    Monitor.Wait(work, wait);
                }
                if (work.Count > 0) next = work.Dequeue();
                else if (stopping) break;
            }
            if (next is not null) Safe(next);
            if (gate.TakeDue() is { } due) Safe(() => Write(due, final: false));
        }
        Safe(Teardown);
    }

    private void Init()
    {
        enumerator = new MMDeviceEnumerator();
        // false: raise on the audio worker thread; handlers only enqueue work.
        deviceEvents = enumerator.CreateNotificationClient(useSynchronizationContext: false);
        deviceEvents.DefaultDeviceChanged += (_, e) =>
        {
            if (e.Flow == DataFlow.Render && e.Role is Role.Multimedia or Role.Console)
                Post(() => Bind());
        };
        deviceEvents.DeviceRemoved += (_, e) => Post(() => { if (e.DeviceId == device?.ID) Bind(force: true); });
        deviceEvents.DeviceStateChanged += (_, e) => Post(() =>
        {
            if (e.NewState != DeviceState.Active && e.DeviceId == device?.ID) Bind(force: true);
        });
        Bind();
    }

    private void Teardown()
    {
        if (gate.Pending is { } pending) Write(pending, final: false); // the last value is always written
        deviceEvents?.Dispose();
        Unbind();
        enumerator?.Dispose();
    }

    private void Bind(bool force = false)
    {
        MMDevice? next = null;
        try
        {
            enumerator!.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out next);
        }
        catch (Exception ex)
        {
            Log.Warn($"Reading default output device failed: {ex.Message}");
        }

        if (!force && next is not null && device is not null && next.ID == device.ID)
        {
            next.Dispose();
            return;
        }

        Unbind();
        if (next is null)
        {
            Log.Info("No default output device");
            Publish(Unavailable, raise: true);
            return;
        }

        try
        {
            var ep = next.AudioEndpointVolume;
            var gen = ++generation;
            volumeHandler = data =>
            {
                // Copy now: the audio thread owns the notification data.
                var (volume, muted) = (data.MasterVolume, data.Muted);
                Post(() => { if (gen == generation) OnNotification(volume, muted); });
            };
            ep.OnVolumeNotification += volumeHandler;
            device = next;
            endpoint = ep;
            var name = next.FriendlyName;
            Log.Info($"Volume bound to '{name}'");
            Publish(new VolumeState(ep.MasterVolumeLevelScalar, ep.Mute, true, name), raise: true);
        }
        catch (Exception ex)
        {
            Log.Error("Binding output device failed", ex);
            Unbind();
            next.Dispose();
            Publish(Unavailable, raise: true);
        }
    }

    private void Unbind()
    {
        generation++;
        if (endpoint is not null)
        {
            try
            {
                if (volumeHandler is not null) endpoint.OnVolumeNotification -= volumeHandler;
                endpoint.Dispose();
            }
            catch (Exception ex)
            {
                Log.Warn($"Releasing endpoint volume failed: {ex.Message}");
            }
        }
        try { device?.Dispose(); } catch { /* device already gone */ }
        endpoint = null;
        device = null;
        volumeHandler = null;
    }

    private void SetVolumeCore(float value, bool final)
    {
        if (gate.Submit(value, final) is { } now) Write(now, final);
    }

    private void Write(float value, bool final)
    {
        if (endpoint is null) return;
        var current = State;
        var unmute = current.Muted && value > 0;
        try
        {
            if (unmute) endpoint.Mute = false;
            endpoint.MasterVolumeLevelScalar = value;
        }
        catch (Exception ex)
        {
            Log.Warn($"Writing volume failed, re-binding: {ex.Message}");
            Bind(force: true);
            return;
        }
        // Mid-drag writes stay silent so the slider is never pushed to an older value.
        Publish(current with { Volume = value, Muted = current.Muted && !unmute }, raise: final || unmute);
    }

    private void OnNotification(float volume, bool muted)
    {
        var current = State;
        // An echo of our own write keeps our value; a real external change comes through.
        var next = current with { Volume = gate.IsEcho(volume) ? current.Volume : volume, Muted = muted };
        Publish(next, raise: true);
    }

    private void Publish(VolumeState next, bool raise)
    {
        lock (stateLock)
        {
            if (next == state) return;
            state = next;
        }
        if (!raise) return;
        try
        {
            Changed?.Invoke(next);
        }
        catch (Exception ex)
        {
            Log.Error("Volume Changed handler threw", ex);
        }
    }

    private static void Safe(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Log.Error("Volume worker error", ex);
        }
    }
}
