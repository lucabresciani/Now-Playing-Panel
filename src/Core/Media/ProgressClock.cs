namespace CoolMediaPlayer.Core.Media;

/// <summary>Extrapolates the playback position between the (infrequent) timeline updates the OS delivers.</summary>
public static class ProgressClock
{
    public static TimeSpan Estimate(MediaSnapshot s, DateTimeOffset now)
    {
        var position = s.Position;
        if (s.State == PlaybackState.Playing)
        {
            var elapsed = now - s.PositionUpdatedAt;
            if (elapsed > TimeSpan.Zero)
                position += elapsed * (s.PlaybackRate > 0 ? s.PlaybackRate : 1);
        }

        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        if (s.Duration > TimeSpan.Zero && position > s.Duration) position = s.Duration;
        return position;
    }
}
