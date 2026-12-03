using CoolMediaPlayer.Core.Audio;
using Xunit.Abstractions;

/// <summary>
/// Read-only checks against the real audio stack: these only Start, read State and Dispose.
/// They must never call SetVolume, Step or ToggleMute.
/// </summary>
public class VolumeServiceTests(ITestOutputHelper output)
{
    [Fact]
    public void StateIsUnavailableBeforeStart()
    {
        using var service = new VolumeService();
        Assert.Equal(default, service.State);
    }

    [Fact]
    public void StartsFromStaThreadAndReadsMasterVolume()
    {
        VolumeState state = default;
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                using var service = new VolumeService();
                service.Start();
                state = service.State;
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        Assert.True(sta.Join(TimeSpan.FromSeconds(10)), "Start/Dispose hung");
        Assert.Null(error);

        output.WriteLine($"Live probe: {state}");
        if (state.Available)
        {
            Assert.InRange(state.Volume, 0f, 1f);
            Assert.False(string.IsNullOrEmpty(state.DeviceName));
        }
    }
}
