using Windows.Media.Control;
using Windows.System;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace CoolMediaPlayer.Core.Media;

/// <summary>
/// Follows the Windows media sessions (GSMTC), picks one with <see cref="SessionPicker"/> and exposes it as
/// <see cref="MediaSnapshot"/>s. All OS callbacks are serialized internally; nothing here throws to the caller.
/// </summary>
public sealed class MediaService : IAsyncDisposable
{
    private const long MaxThumbnailBytes = 4 * 1024 * 1024;
    private static readonly TimeSpan MediaDebounce = TimeSpan.FromMilliseconds(250);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<Session> _watched = new(ReferenceEqualityComparer.Instance);
    private readonly TrackArt _art = new();

    private Manager? _manager;
    private volatile Session? _session;
    private string _appId = "";
    private string _title = "", _artist = "", _album = "", _trackKey = "";
    private byte[]? _thumbnail;
    private CancellationTokenSource? _debounce;
    private volatile bool _disposed;
    private volatile MediaSnapshot? _current;

    public MediaSnapshot? Current => _current;

    /// <summary>Raised when <see cref="Current"/> changes; null means no session. May fire on a background thread.</summary>
    public event Action<MediaSnapshot?>? SnapshotChanged;

    public async Task StartAsync()
    {
        if (_manager is not null || _disposed) return;
        try
        {
            var manager = await Manager.RequestAsync();
            await _gate.WaitAsync();
            try
            {
                if (_manager is not null || _disposed) return;
                _manager = manager;
                manager.SessionsChanged += OnSessionsChanged;
                manager.CurrentSessionChanged += OnCurrentSessionChanged;
            }
            finally { _gate.Release(); }
        }
        catch (Exception ex)
        {
            Log.Error("Media: session manager unavailable", ex);
            return;
        }
        await RunAsync("start", () => RefreshAsync(rebind: false));
    }

    public Task<bool> TogglePlayPauseAsync() => TryAsync("play/pause", s => s.TryTogglePlayPauseAsync().AsTask());
    public Task<bool> NextAsync() => TryAsync("next", s => s.TrySkipNextAsync().AsTask());
    public Task<bool> PreviousAsync() => TryAsync("previous", s => s.TrySkipPreviousAsync().AsTask());

    public Task<bool> SeekAsync(TimeSpan position) =>
        TryAsync("seek", s => s.TryChangePlaybackPositionAsync(Math.Max(0, position.Ticks)).AsTask());

    public async Task LaunchSpotifyAsync()
    {
        try
        {
            if (!await Launcher.LaunchUriAsync(new Uri("spotify:")))
                Log.Warn("Media: launching Spotify returned false (not installed?)");
        }
        catch (Exception ex)
        {
            Log.Error("Media: launching Spotify failed", ex);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        Interlocked.Exchange(ref _debounce, null)?.Cancel();
        await _gate.WaitAsync();
        try
        {
            if (_manager is { } m)
            {
                Swallow(() => m.SessionsChanged -= OnSessionsChanged);
                Swallow(() => m.CurrentSessionChanged -= OnCurrentSessionChanged);
            }
            Bind(null);
            WatchOnly([]);
            _manager = null;
        }
        finally { _gate.Release(); }
    }

    // ---- OS callbacks (background threads) ----

    private void OnSessionsChanged(Manager sender, SessionsChangedEventArgs args) => Refresh("sessions changed");
    private void OnCurrentSessionChanged(Manager sender, CurrentSessionChangedEventArgs args) => Refresh("current session changed");
    private void OnPlaybackInfoChanged(Session sender, PlaybackInfoChangedEventArgs args) => Refresh("playback info changed");

    private void OnTimelineChanged(Session sender, TimelinePropertiesChangedEventArgs args)
    {
        if (!ReferenceEquals(sender, _session)) return;
        _ = RunAsync("timeline", () =>
        {
            if (ReferenceEquals(sender, _session)) Publish();
            return Task.CompletedTask;
        });
    }

    private void OnMediaPropertiesChanged(Session sender, MediaPropertiesChangedEventArgs args)
    {
        if (!ReferenceEquals(sender, _session)) return;
        var cts = new CancellationTokenSource();
        Interlocked.Exchange(ref _debounce, cts)?.Cancel();
        _ = DebouncedTrackRefreshAsync(sender, cts.Token);
    }

    private async Task DebouncedTrackRefreshAsync(Session session, CancellationToken token)
    {
        try { await Task.Delay(MediaDebounce, token); }
        catch (OperationCanceledException) { return; }
        await RunAsync("media properties", async () =>
        {
            if (!ReferenceEquals(session, _session)) return;
            await LoadTrackAsync(session);
            Publish();
        });
    }

    private void Refresh(string reason) => _ = RunAsync(reason, () => RefreshAsync(rebind: false));

    // ---- core (always under _gate) ----

    /// <summary>Runs <paramref name="work"/> under the gate. A failure (typically a COM error from a session that
    /// went away) is logged and followed by one forced re-pick/rebind.</summary>
    private async Task RunAsync(string what, Func<Task> work, bool isRecovery = false)
    {
        if (_disposed) return;
        var failed = false;
        await _gate.WaitAsync();
        try
        {
            if (!_disposed && _manager is not null) await work();
        }
        catch (Exception ex)
        {
            failed = true;
            Log.Warn($"Media: {what} failed ({ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message})");
        }
        finally { _gate.Release(); }

        if (failed && !isRecovery)
            await RunAsync("rebind", () => RefreshAsync(rebind: true), isRecovery: true);
    }

    private async Task RefreshAsync(bool rebind)
    {
        var manager = _manager!;
        var sessions = manager.GetSessions().ToList();
        WatchOnly(sessions);

        var infos = sessions.Select(s => new SessionInfo(AppIdOf(s), StateOf(s))).ToList();
        var currentId = Safe(() => manager.GetCurrentSession()?.SourceAppUserModelId);
        var index = SessionPicker.Pick(infos, currentId);
        var chosen = index >= 0 ? sessions[index] : null;

        if (rebind || !ReferenceEquals(chosen, _session))
        {
            Bind(chosen);
            if (chosen is not null) await LoadTrackAsync(chosen);
        }
        Publish();
    }

    private void Bind(Session? session)
    {
        Interlocked.Exchange(ref _debounce, null)?.Cancel();
        if (_session is { } old)
        {
            Swallow(() => old.MediaPropertiesChanged -= OnMediaPropertiesChanged);
            Swallow(() => old.TimelinePropertiesChanged -= OnTimelineChanged);
        }

        var oldId = _session is null ? null : _appId;
        _session = session;
        _appId = session is null ? "" : AppIdOf(session);
        (_title, _artist, _album, _trackKey, _thumbnail) = ("", "", "", "", null);
        _art.Reset();

        if (session is not null)
        {
            session.MediaPropertiesChanged += OnMediaPropertiesChanged;
            session.TimelinePropertiesChanged += OnTimelineChanged;
        }
        var newId = session is null ? null : _appId;
        if (oldId != newId)
            Log.Info($"Media: following {newId ?? "(no session)"}");
    }

    /// <summary>Keeps a PlaybackInfoChanged subscription on every live session, so e.g. Spotify starting
    /// to play while another app is shown triggers a re-pick.</summary>
    private void WatchOnly(IReadOnlyCollection<Session> sessions)
    {
        var live = new HashSet<Session>(sessions, ReferenceEqualityComparer.Instance);
        foreach (var gone in _watched.Where(s => !live.Contains(s)).ToList())
        {
            Swallow(() => gone.PlaybackInfoChanged -= OnPlaybackInfoChanged);
            _watched.Remove(gone);
        }
        foreach (var s in live)
        {
            if (_watched.Add(s))
                s.PlaybackInfoChanged += OnPlaybackInfoChanged;
        }
    }

    private async Task LoadTrackAsync(Session session)
    {
        var props = await session.TryGetMediaPropertiesAsync();
        _title = props?.Title ?? "";
        _artist = (string.IsNullOrEmpty(props?.Artist) ? props?.AlbumArtist : props.Artist) ?? "";
        _album = props?.AlbumTitle ?? "";
        _trackKey = TrackArt.KeyFor(_appId, _title, _artist, _album);
        _thumbnail = _art.Resolve(_trackKey, props?.Thumbnail is { } thumb ? await ReadThumbnailAsync(thumb) : null);
    }

    private static async Task<byte[]?> ReadThumbnailAsync(Windows.Storage.Streams.IRandomAccessStreamReference reference)
    {
        try
        {
            using var stream = await reference.OpenReadAsync();
            if (stream.Size == 0 || stream.Size > MaxThumbnailBytes) return null;
            using var input = stream.AsStreamForRead();
            using var buffer = new MemoryStream((int)stream.Size);
            await input.CopyToAsync(buffer);
            return buffer.ToArray();
        }
        catch (Exception ex)
        {
            Log.Warn($"Media: thumbnail unreadable ({ex.Message})");
            return null;
        }
    }

    /// <summary>Reads playback info and timeline from the bound session and raises SnapshotChanged if anything differs.</summary>
    private void Publish()
    {
        MediaSnapshot? next = null;
        if (_session is { } s)
        {
            var playback = s.GetPlaybackInfo();
            var controls = playback?.Controls;
            var timeline = s.GetTimelineProperties();
            var updatedAt = timeline?.LastUpdatedTime ?? default;
            if (updatedAt.Year < 2000) updatedAt = DateTimeOffset.Now; // unset by the app

            next = new MediaSnapshot(
                SourceAppId: _appId,
                IsSpotify: SessionPicker.IsSpotify(_appId),
                Title: _title,
                Artist: _artist,
                Album: _album,
                Thumbnail: _thumbnail,
                TrackKey: _trackKey,
                State: Map(playback?.PlaybackStatus),
                Position: timeline?.Position ?? TimeSpan.Zero,
                Duration: timeline is null ? TimeSpan.Zero : timeline.EndTime - timeline.StartTime,
                PositionUpdatedAt: updatedAt,
                PlaybackRate: playback?.PlaybackRate is > 0 and var rate ? rate : 1,
                CanPlayPause: controls is not null && (controls.IsPlayPauseToggleEnabled || controls.IsPlayEnabled || controls.IsPauseEnabled),
                CanNext: controls?.IsNextEnabled ?? false,
                CanPrevious: controls?.IsPreviousEnabled ?? false,
                CanSeek: controls?.IsPlaybackPositionEnabled ?? false);
        }

        if (next == _current) return;
        _current = next;
        try { SnapshotChanged?.Invoke(next); }
        catch (Exception ex) { Log.Error("Media: SnapshotChanged handler threw", ex); }
    }

    private async Task<bool> TryAsync(string what, Func<Session, Task<bool>> action)
    {
        var session = _session;
        if (session is null || _disposed) return false;
        try
        {
            return await action(session);
        }
        catch (Exception ex)
        {
            Log.Warn($"Media: {what} failed ({ex.Message})");
            Refresh("command failed");
            return false;
        }
    }

    internal static PlaybackState Map(Status? status) => status switch
    {
        Status.Closed => PlaybackState.Closed,
        Status.Opened => PlaybackState.Opened,
        Status.Changing => PlaybackState.Changing,
        Status.Stopped => PlaybackState.Stopped,
        Status.Playing => PlaybackState.Playing,
        Status.Paused => PlaybackState.Paused,
        _ => PlaybackState.Unknown,
    };

    private static string AppIdOf(Session s) => Safe(() => s.SourceAppUserModelId) ?? "";
    private static PlaybackState StateOf(Session s) => Safe(() => Map(s.GetPlaybackInfo()?.PlaybackStatus));

    private static T? Safe<T>(Func<T> read)
    {
        try { return read(); }
        catch { return default; }
    }

    private static void Swallow(Action action)
    {
        try { action(); }
        catch { /* stale session: nothing left to unsubscribe from */ }
    }
}
