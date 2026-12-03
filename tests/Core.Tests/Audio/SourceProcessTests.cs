using CoolMediaPlayer.Core.Audio;

public class SourceProcessTests
{
    [Theory]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")] // Microsoft Store Spotify (seen live)
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("Chrome", "chrome")]
    [InlineData("MSEdge", "msedge")]
    [InlineData("308046B0AF4A39CB", null)]                                  // Firefox's opaque AUMID: no mapping
    [InlineData("FakeMediaSource.exe", "FakeMediaSource")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", null)]
    [InlineData("", null)]
    public void Maps_session_app_ids_to_process_names(string appId, string? expected) =>
        Assert.Equal(expected, SourceProcess.ProcessNameFor(appId));
}
