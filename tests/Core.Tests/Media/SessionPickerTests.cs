using CoolMediaPlayer.Core.Media;
using static CoolMediaPlayer.Core.Media.PlaybackState;

public class SessionPickerTests
{
    private const string Spotify = "Spotify.exe";
    private const string StoreSpotify = "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify";
    private const string Chrome = "Chrome";
    private const string Edge = "MSEdge";

    private static int Pick(string? current, params (string AppId, PlaybackState State)[] sessions) =>
        SessionPicker.Pick(sessions.Select(s => new SessionInfo(s.AppId, s.State)).ToList(), current);

    [Fact]
    public void EmptyGivesMinusOne() => Assert.Equal(-1, Pick(null));

    [Fact]
    public void PlayingSpotifyBeatsEverything() =>
        Assert.Equal(2, Pick(Chrome, (Chrome, Playing), (Edge, Playing), (Spotify, Playing)));

    [Fact]
    public void SpotifyMatchIsCaseInsensitiveAndCoversStoreAppId() =>
        Assert.Equal(1, Pick(null, (Chrome, Playing), (StoreSpotify.ToUpperInvariant(), Playing)));

    [Fact]
    public void OtherPlayingBeatsPausedSpotify() =>
        Assert.Equal(1, Pick(Spotify, (Spotify, Paused), (Chrome, Playing)));

    [Fact]
    public void PlayingSystemCurrentPreferredAmongNonSpotify() =>
        Assert.Equal(2, Pick(Edge, (Spotify, Paused), (Chrome, Playing), (Edge, Playing)));

    [Fact]
    public void FirstPlayingWhenCurrentIsNotPlaying() =>
        Assert.Equal(1, Pick(Edge, (Edge, Paused), (Chrome, Playing)));

    [Fact]
    public void PausedSpotifyBeatsSystemCurrent() =>
        Assert.Equal(1, Pick(Chrome, (Chrome, Paused), (Spotify, Paused)));

    [Fact]
    public void PausedSpotifyPreferredOverOtherSpotifyStates() =>
        Assert.Equal(1, Pick(null, (Spotify, Stopped), (StoreSpotify, Paused)));

    [Fact]
    public void AnySpotifyWhenNothingPlayingOrPaused() =>
        Assert.Equal(1, Pick(Chrome, (Chrome, Stopped), (Spotify, Closed)));

    [Fact]
    public void SystemCurrentWhenNoSpotifyAndNothingPlaying() =>
        Assert.Equal(1, Pick("msedge", (Chrome, Paused), (Edge, Paused)));

    [Fact]
    public void FirstAsLastResort()
    {
        Assert.Equal(0, Pick(null, (Chrome, Paused), (Edge, Stopped)));
        Assert.Equal(0, Pick("Unknown.exe", (Chrome, Paused), (Edge, Stopped)));
    }
}
