using NowPlayingPanel.Core.Media;

public class ProgressClockTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static MediaSnapshot Snap(PlaybackState state, double position, double duration, double rate = 1) =>
        new("Spotify.exe", true, "t", "a", "b", null, "k", state,
            TimeSpan.FromSeconds(position), TimeSpan.FromSeconds(duration), T0, rate, true, true, true, true);

    [Fact]
    public void AdvancesWhilePlaying() =>
        Assert.Equal(TimeSpan.FromSeconds(15), ProgressClock.Estimate(Snap(PlaybackState.Playing, 10, 100), T0.AddSeconds(5)));

    [Fact]
    public void AppliesPlaybackRate() =>
        Assert.Equal(TimeSpan.FromSeconds(20), ProgressClock.Estimate(Snap(PlaybackState.Playing, 10, 100, rate: 2), T0.AddSeconds(5)));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonPositiveRateTreatedAsOne(double rate) =>
        Assert.Equal(TimeSpan.FromSeconds(15), ProgressClock.Estimate(Snap(PlaybackState.Playing, 10, 100, rate), T0.AddSeconds(5)));

    [Theory]
    [InlineData(PlaybackState.Paused)]
    [InlineData(PlaybackState.Stopped)]
    [InlineData(PlaybackState.Changing)]
    [InlineData(PlaybackState.Unknown)]
    public void FrozenWhenNotPlaying(PlaybackState state) =>
        Assert.Equal(TimeSpan.FromSeconds(10), ProgressClock.Estimate(Snap(state, 10, 100), T0.AddSeconds(30)));

    [Fact]
    public void ClampsToDuration() =>
        Assert.Equal(TimeSpan.FromSeconds(100), ProgressClock.Estimate(Snap(PlaybackState.Playing, 90, 100), T0.AddMinutes(5)));

    [Fact]
    public void NoUpperClampWithoutDuration() =>
        Assert.Equal(TimeSpan.FromSeconds(310), ProgressClock.Estimate(Snap(PlaybackState.Playing, 10, 0), T0.AddMinutes(5)));

    [Fact]
    public void NeverNegativeAndNeverRunsBackwards()
    {
        Assert.Equal(TimeSpan.Zero, ProgressClock.Estimate(Snap(PlaybackState.Paused, -3, 100), T0));
        // A sample stamped in the future (clock skew) must not move the estimate backwards.
        Assert.Equal(TimeSpan.FromSeconds(10), ProgressClock.Estimate(Snap(PlaybackState.Playing, 10, 100), T0.AddSeconds(-5)));
    }
}
