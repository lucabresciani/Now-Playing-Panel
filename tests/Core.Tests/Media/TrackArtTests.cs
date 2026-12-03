using CoolMediaPlayer.Core.Media;

public class TrackArtTests
{
    private static readonly string KeyA = TrackArt.KeyFor("Spotify.exe", "Song A", "Artist", "Album");
    private static readonly string KeyB = TrackArt.KeyFor("Spotify.exe", "Song B", "Artist", "Album");

    [Fact]
    public void KeyIsStableAndDistinguishesFields()
    {
        Assert.Equal(KeyA, TrackArt.KeyFor("Spotify.exe", "Song A", "Artist", "Album"));
        Assert.Equal(KeyA, TrackArt.KeyFor(" Spotify.exe", "Song A ", "Artist", "Album"));
        Assert.NotEqual(KeyA, KeyB);
        Assert.NotEqual(KeyA, TrackArt.KeyFor("Chrome", "Song A", "Artist", "Album"));
        // Field boundaries matter: ("ab","c") is not ("a","bc").
        Assert.NotEqual(TrackArt.KeyFor("x", "ab", "c", ""), TrackArt.KeyFor("x", "a", "bc", ""));
    }

    [Fact]
    public void KeepsArtForSameTrackWhenThumbnailMissing()
    {
        var art = new TrackArt();
        var a = new byte[] { 1, 2, 3 };
        Assert.Same(a, art.Resolve(KeyA, a));
        Assert.Same(a, art.Resolve(KeyA, null));
    }

    [Fact]
    public void NewThumbnailForSameTrackReplacesArt()
    {
        var art = new TrackArt();
        art.Resolve(KeyA, [1]);
        var newer = new byte[] { 9 };
        Assert.Same(newer, art.Resolve(KeyA, newer));
    }

    [Fact]
    public void IdenticalBytesKeepSameInstance()
    {
        var art = new TrackArt();
        var a = new byte[] { 1, 2, 3 };
        art.Resolve(KeyA, a);
        Assert.Same(a, art.Resolve(KeyA, [1, 2, 3]));
    }

    [Fact]
    public void NewTrackDropsOldArtUntilItsOwnArrives()
    {
        var art = new TrackArt();
        art.Resolve(KeyA, [1]);
        Assert.Null(art.Resolve(KeyB, null));
        var b = new byte[] { 2 };
        Assert.Same(b, art.Resolve(KeyB, b));
    }

    [Fact]
    public void ResetForgetsEverything()
    {
        var art = new TrackArt();
        art.Resolve(KeyA, [1]);
        art.Reset();
        Assert.Null(art.Resolve(KeyA, null));
    }
}
