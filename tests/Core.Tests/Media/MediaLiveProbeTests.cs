using CoolMediaPlayer.Core.Media;
using Windows.Media.Control;
using Xunit.Abstractions;

/// <summary>Skipped unless CMP_LIVE=1. Runs only when explicitly requested.</summary>
public sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("CMP_LIVE") != "1")
            Skip = "Live probe: set CMP_LIVE=1 to run.";
    }
}

/// <summary>
/// READ-ONLY probes against the real Windows media sessions. They list and observe; they never send
/// play/pause/skip/seek and never touch volume.
/// Run: set CMP_LIVE=1, then dotnet test --filter Category=live --logger "console;verbosity=detailed".
/// </summary>
[Trait("Category", "live")]
public class MediaLiveProbeTests(ITestOutputHelper output)
{
    [LiveFact]
    public async Task ListSessions()
    {
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var sessions = manager.GetSessions();
        output.WriteLine($"Sessions: {sessions.Count}; system current: {manager.GetCurrentSession()?.SourceAppUserModelId ?? "(none)"}");
        output.WriteLine($"Session RCWs stable across GetSessions(): {sessions.Zip(manager.GetSessions()).All(p => ReferenceEquals(p.First, p.Second))}");

        foreach (var s in sessions)
        {
            var info = s.GetPlaybackInfo();
            var props = await s.TryGetMediaPropertiesAsync();
            var tl = s.GetTimelineProperties();
            long thumbBytes = -1;
            if (props?.Thumbnail is { } t)
            {
                using var stream = await t.OpenReadAsync();
                thumbBytes = (long)stream.Size;
            }
            output.WriteLine($"- AppId: {s.SourceAppUserModelId}");
            output.WriteLine($"  Status: {info?.PlaybackStatus}  Rate: {info?.PlaybackRate}  Type: {info?.PlaybackType}");
            output.WriteLine($"  Title: '{props?.Title}'  Artist: '{props?.Artist}'  AlbumArtist: '{props?.AlbumArtist}'  Album: '{props?.AlbumTitle}'  Track#: {props?.TrackNumber}");
            output.WriteLine($"  Thumbnail: {(thumbBytes < 0 ? "none" : $"{thumbBytes} bytes")}");
            output.WriteLine($"  Timeline: pos {tl?.Position} / start {tl?.StartTime} / end {tl?.EndTime}  updated {tl?.LastUpdatedTime:O}");
            var c = info?.Controls;
            output.WriteLine($"  Controls: playPause={c?.IsPlayPauseToggleEnabled} play={c?.IsPlayEnabled} pause={c?.IsPauseEnabled} next={c?.IsNextEnabled} prev={c?.IsPreviousEnabled} seek={c?.IsPlaybackPositionEnabled}");
        }
    }

    [LiveFact]
    public async Task ServiceSnapshot()
    {
        await using var service = new MediaService();
        var changes = 0;
        service.SnapshotChanged += _ => Interlocked.Increment(ref changes);
        await service.StartAsync();
        await Task.Delay(1500);

        var s = service.Current;
        output.WriteLine($"SnapshotChanged fired {changes}x");
        if (s is null)
        {
            output.WriteLine("Current: null (no session)");
            return;
        }
        output.WriteLine($"Chosen: {s.SourceAppId} (Spotify: {s.IsSpotify}) {s.State}");
        output.WriteLine($"Track: '{s.Title}' / '{s.Artist}' / '{s.Album}'  art: {s.Thumbnail?.Length.ToString() ?? "none"} bytes");
        output.WriteLine($"Position: {s.Position} of {s.Duration} @ {s.PositionUpdatedAt:O} rate {s.PlaybackRate}; estimate now {ProgressClock.Estimate(s, DateTimeOffset.Now)}");
        output.WriteLine($"Can: playPause={s.CanPlayPause} next={s.CanNext} prev={s.CanPrevious} seek={s.CanSeek}");
    }
}
