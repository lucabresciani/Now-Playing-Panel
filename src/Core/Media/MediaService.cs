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
    /// <summary>Upper bound for OS awaits made under the gate: a hung source app must not freeze the service.</summary>
    private static readonly TimeSpan OsTimeout = TimeSpan.FromSeconds(2);
    /// <summary>A track that arrives without art is asked again after these pauses: some apps (Spotify) publish the
    /// title first and the thumbnail later, and do not always announce it.</summary>
    private static readonly TimeSpan[] ArtRetryDelays = [.. new[] { 0.5, 1, 2, 4, 8 }.Select(TimeSpan.FromSeconds)];

    /// <summary>Test hook (CMP_FOLLOW_ONLY): follow only sessions whose app id contains this text.</summary>
    private static readonly string? FollowOnly =
        Environment.GetEnvironmentVariable("CMP_FOLLOW_ONLY") is { Length: > 0 } f ? f : null;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<Session> _watched = new(ReferenceEqualityComparer.Instance);
    private readonly TrackArt _art = new();

    private Manager? _manager;
    private volatile Session? _session;
    private string _appId = "";
    private string _title = "", _artist = "", _album = "", _trackKey = "";
    private byte[]? _thumbnail;
    private CancellationTokenSource? _debounce;
    private CancellationTokenSource? _artRetry;
    private string _artMiss = ""; // why the current track has no art, for the log
    private volatile bool _disposed;
    private volatile MediaSnapshot? _current;
    private readonly Lock _raiseLock = new();
    private MediaSnapshot? _raised;

    public MediaSnapshot? Current => _current;

    /// <summary>Raised when <see cref="Current"/> changes; null means no session. May fire on any thread (normally a background one),
    /// outside the service's internal lock, one invocation at a time; rapid changes may be coalesced into the latest.</summary>
    public event Action<MediaSnapshot?>? SnapshotChanged;

    public async Task StartAsync()
    {
        if (_manager is not null || _disposed) return;
        try
        {
            var manager = await Manager.RequestAsync().AsTask().ConfigureAwait(false);
            await _gate.WaitAsync().ConfigureAwait(false);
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
        await RunAsync("start", () => RefreshAsync(rebind: false)).ConfigureAwait(false);
    }

    public Task<bool> TogglePlayPauseAsync() => TryAsync("play/pause", s => s.TryTogglePlayPauseAsync().AsTask());
    public Task<bool> NextAsync() => TryAsync("next", s => s.TrySkipNextAsync().AsTask());
    public Task<bool> PreviousAsync() => TryAsync("previous", s => s.TrySkipPreviousAsync().AsTask());

    public Task<bool> SeekAsync(TimeSpan position) =>
        TryAsync("seek", s => s.TryChangePlaybackPositionAsync(Math.Max(0, position.Ticks)).AsTask());

    public Task<bool> ToggleShuffleAsync() =>
        TryAsync("shuffle", s => s.TryChangeShuffleActiveAsync(!(_current?.Shuffle ?? false)).AsTask());

    /// <summary>Off → whole list → single track → off, like Spotify's own button.</summary>
    public Task<bool> CycleRepeatAsync() => TryAsync("repeat", s => s.TryChangeAutoRepeatModeAsync(_current?.Repeat switch
    {
        RepeatMode.List => Windows.Media.MediaPlaybackAutoRepeatMode.Track,
        RepeatMode.Track => Windows.Media.MediaPlaybackAutoRepeatMode.None,
        _ => Windows.Media.MediaPlaybackAutoRepeatMode.List,
    }).AsTask());

    public async Task LaunchSpotifyAsync()
    {
        try
        {
            if (!await Launcher.LaunchUriAsync(new Uri("spotify:")).AsTask().ConfigureAwait(false))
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
        Interlocked.Exchange(ref _artRetry, null)?.Cancel();
        await _gate.WaitAsync().ConfigureAwait(false);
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

    // Timeline and media-property handlers are only attached to the bound session, so they don't filter on
    // `sender`: WinRT doesn't promise that sender is the same wrapper as _session. A late event from a session
    // that was just unbound costs one harmless re-read of the current one.
    private void OnTimelineChanged(Session sender, TimelinePropertiesChangedEventArgs args) =>
        _ = RunAsync("timeline", () =>
        {
            Publish();
            return Task.CompletedTask;
        });

    private void OnMediaPropertiesChanged(Session sender, MediaPropertiesChangedEventArgs args)
    {
        var cts = new CancellationTokenSource();
        Interlocked.Exchange(ref _debounce, cts)?.Cancel();
        _ = DebouncedTrackRefreshAsync(cts.Token);
    }

    private async Task DebouncedTrackRefreshAsync(CancellationToken token)
    {
        try { await Task.Delay(MediaDebounce, token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }
        await RunAsync("media properties", async () =>
        {
            if (token.IsCancellationRequested || _session is not { } session) return; // rebound meanwhile
            await LoadTrackAsync(session).ConfigureAwait(false);
            Publish();
        }).ConfigureAwait(false);
    }

    private void Refresh(string reason) => _ = RunAsync(reason, () => RefreshAsync(rebind: false));

    // ---- core (always under _gate) ----

    /// <summary>Runs <paramref name="work"/> under the gate, then raises SnapshotChanged outside it. A failure
    /// (typically a COM error or timeout from a session that went away) is logged and followed by one forced
    /// re-pick/rebind.</summary>
    internal async Task RunAsync(string what, Func<Task> work, bool isRecovery = false)
    {
        if (_disposed) return;
        var failed = false;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_disposed) await work().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            failed = true;
            Log.Warn($"Media: {what} failed ({ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message})");
        }
        finally { _gate.Release(); }

        RaiseIfChanged();
        if (failed && !isRecovery)
            await RunAsync("rebind", () => RefreshAsync(rebind: true), isRecovery: true).ConfigureAwait(false);
    }

    private async Task RefreshAsync(bool rebind)
    {
        if (_manager is not { } manager) return;
        var sessions = manager.GetSessions().ToList();
        if (FollowOnly is { } only) // test hook: a soak instance follows only the fake source, never the user's music
            sessions = sessions.Where(s => AppIdOf(s).Contains(only, StringComparison.OrdinalIgnoreCase)).ToList();
        WatchOnly(sessions);

        var infos = sessions.Select(s => new SessionInfo(AppIdOf(s), StateOf(s))).ToList();
        var currentId = Safe(() => manager.GetCurrentSession()?.SourceAppUserModelId);
        var index = SessionPicker.Pick(infos, currentId);
        var chosen = index >= 0 ? sessions[index] : null;

        if (rebind || !ReferenceEquals(chosen, _session))
        {
            Bind(chosen);
            if (chosen is not null) await LoadTrackAsync(chosen).ConfigureAwait(false);
        }
        Publish();
    }

    private void Bind(Session? session)
    {
        Interlocked.Exchange(ref _debounce, null)?.Cancel();
        Interlocked.Exchange(ref _artRetry, null)?.Cancel();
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

    /// <summary>Re-reads the art of the current track if it has none (the panel calls this when it is shown).</summary>
    public void RecheckArt() => _ = RunAsync("art recheck", async () =>
    {
        if (_session is not { } session || _thumbnail is not null) return;
        await LoadTrackAsync(session, retryMissingArt: false).ConfigureAwait(false);
        Publish();
    });

    private async Task LoadTrackAsync(Session session, bool retryMissingArt = true)
    {
        var props = await session.TryGetMediaPropertiesAsync().AsTask().WaitAsync(OsTimeout).ConfigureAwait(false);
        _title = props?.Title ?? "";
        _artist = (string.IsNullOrEmpty(props?.Artist) ? props?.AlbumArtist : props.Artist) ?? "";
        _album = props?.AlbumTitle ?? "";
        _trackKey = TrackArt.KeyFor(_appId, _title, _artist, _album);
        var incoming = props?.Thumbnail is { } thumb ? await ReadThumbnailAsync(thumb, OsTimeout).ConfigureAwait(false) : null;
        _thumbnail = _art.Resolve(_trackKey, incoming);
        if (_thumbnail is not null) return;

        _artMiss = props?.Thumbnail is null ? "the app sent no thumbnail" : "its thumbnail was empty or unreadable";
        if (retryMissingArt && _title.Length > 0) ScheduleArtRetry(session, _trackKey);
    }

    private void ScheduleArtRetry(Session session, string trackKey)
    {
        var cts = new CancellationTokenSource();
        Interlocked.Exchange(ref _artRetry, cts)?.Cancel();
        _ = RetryArtAsync(session, trackKey, cts.Token);
    }

    private async Task RetryArtAsync(Session session, string trackKey, CancellationToken token)
    {
        foreach (var delay in ArtRetryDelays)
        {
            try { await Task.Delay(delay, token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }

            var settled = false;
            await RunAsync("art retry", async () =>
            {
                // Rebound or moved on to another track: that path loads (and retries) its own art.
                if (token.IsCancellationRequested || !ReferenceEquals(_session, session) || _trackKey != trackKey) { settled = true; return; }
                await LoadTrackAsync(session, retryMissingArt: false).ConfigureAwait(false);
                settled = _thumbnail is not null || _trackKey != trackKey;
                Publish();
            }).ConfigureAwait(false);
            if (settled || token.IsCancellationRequested) return;
        }
        Log.Info($"Media: no cover art for the current track after {ArtRetryDelays.Length} tries: {_artMiss}");
    }

    /// <summary>Reads the thumbnail bytes; null if missing, oversized, failing or slower than <paramref name="timeout"/>
    /// (the abandoned read finishes or dies on its own).</summary>
    internal static async Task<byte[]?> ReadThumbnailAsync(Windows.Storage.Streams.IRandomAccessStreamReference reference, TimeSpan timeout)
    {
        try
        {
            return await ReadAll().WaitAsync(timeout).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Warn($"Media: thumbnail unreadable ({ex.GetType().Name}: {ex.Message})");
            return null;
        }

        async Task<byte[]?> ReadAll()
        {
            using var stream = await reference.OpenReadAsync().AsTask().ConfigureAwait(false);
            if (stream.Size == 0 || stream.Size > MaxThumbnailBytes) return null;
            using var input = stream.AsStreamForRead();
            using var buffer = new MemoryStream((int)stream.Size);
            await input.CopyToAsync(buffer).ConfigureAwait(false);
            return buffer.ToArray();
        }
    }

    /// <summary>Reads playback info and timeline from the bound session into <see cref="Current"/>;
    /// <see cref="RunAsync"/> raises SnapshotChanged once the gate is released.</summary>
    private void Publish()
    {
        MediaSnapshot? next = null;
        if (_session is { } s)
        {
            var playback = s.GetPlaybackInfo();
            var controls = playback?.Controls;
            var timeline = s.GetTimelineProperties();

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
                PositionUpdatedAt: timeline?.LastUpdatedTime ?? default,
                PlaybackRate: playback?.PlaybackRate is > 0 and var rate ? rate : 1,
                CanPlayPause: controls is not null && (controls.IsPlayPauseToggleEnabled || controls.IsPlayEnabled || controls.IsPauseEnabled),
                CanNext: controls?.IsNextEnabled ?? false,
                CanPrevious: controls?.IsPreviousEnabled ?? false,
                CanSeek: controls?.IsPlaybackPositionEnabled ?? false,
                Shuffle: playback?.IsShuffleActive,
                Repeat: playback?.AutoRepeatMode switch
                {
                    Windows.Media.MediaPlaybackAutoRepeatMode.Track => RepeatMode.Track,
                    Windows.Media.MediaPlaybackAutoRepeatMode.List => RepeatMode.List,
                    Windows.Media.MediaPlaybackAutoRepeatMode.None => RepeatMode.None,
                    _ => null,
                },
                CanShuffle: controls?.IsShuffleEnabled ?? false,
                CanRepeat: controls?.IsRepeatEnabled ?? false);
            next = StabilizeStamp(next, _current, DateTimeOffset.Now);
        }
        Commit(next);
    }

    /// <summary>Some apps never stamp their timeline. Stamping such a sample with "now" on every publish would make
    /// every snapshot look new and restart progress extrapolation from a stale position, so the previous stamp is
    /// kept while the sample (app, track, position, state, rate) is unchanged.</summary>
    internal static MediaSnapshot StabilizeStamp(MediaSnapshot next, MediaSnapshot? previous, DateTimeOffset now)
    {
        if (next.PositionUpdatedAt.Year >= 2000) return next;
        var unchanged = previous is not null && previous.SourceAppId == next.SourceAppId && previous.TrackKey == next.TrackKey
            && previous.Position == next.Position && previous.State == next.State && previous.PlaybackRate == next.PlaybackRate;
        return next with { PositionUpdatedAt = unchanged ? previous!.PositionUpdatedAt : now };
    }

    /// <summary>Sets <see cref="Current"/>; call under the gate.</summary>
    internal void Commit(MediaSnapshot? next)
    {
        if (next != _current) _current = next;
    }

    /// <summary>Delivers the latest <see cref="Current"/> if it differs from the last one delivered. Called after
    /// the gate is released; the separate lock keeps deliveries one at a time and in order.</summary>
    private void RaiseIfChanged()
    {
        lock (_raiseLock)
        {
            var snapshot = _current;
            if (snapshot == _raised) return;
            _raised = snapshot;
            try { SnapshotChanged?.Invoke(snapshot); }
            catch (Exception ex) { Log.Error("Media: SnapshotChanged handler threw", ex); }
        }
    }

    private async Task<bool> TryAsync(string what, Func<Session, Task<bool>> action)
    {
        var session = _session;
        if (session is null || _disposed) return false;
        try
        {
            return await action(session).ConfigureAwait(false);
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
