namespace CoolMediaPlayer.Core.Media;

public enum PlaybackState { Unknown, Stopped, Paused, Playing, Changing, Opened, Closed }

public enum RepeatMode { None, Track, List }

/// <summary>Immutable view of the media session the panel shows.</summary>
/// <param name="Thumbnail">Encoded image bytes (png/jpg as delivered by the OS), or null. Art is kept for the same
/// <paramref name="TrackKey"/> until a newer non-null thumbnail arrives; an unchanged image keeps the same array instance.</param>
/// <param name="TrackKey">Stable identity of the track (AppId + Title + Artist + Album).</param>
/// <param name="Shuffle">Null when the source does not report shuffle (same for <paramref name="Repeat"/>).</param>
/// <param name="PositionUpdatedAt">When <paramref name="Position"/> was sampled; extrapolate with <see cref="ProgressClock"/>.</param>
public sealed record MediaSnapshot(
    string SourceAppId,
    bool IsSpotify,
    string Title,
    string Artist,
    string Album,
    byte[]? Thumbnail,
    string TrackKey,
    PlaybackState State,
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset PositionUpdatedAt,
    double PlaybackRate,
    bool CanPlayPause,
    bool CanNext,
    bool CanPrevious,
    bool CanSeek,
    bool? Shuffle = null,
    RepeatMode? Repeat = null,
    bool CanShuffle = false,
    bool CanRepeat = false);

public sealed record SessionInfo(string AppId, PlaybackState State);
