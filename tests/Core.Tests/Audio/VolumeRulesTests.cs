using NowPlayingPanel.Core.Audio;

public class VolumeRulesTests
{
    private static readonly VolumeState Muted20 = new(0.20f, true, true, "Speakers");
    private static readonly VolumeState Unmuted50 = new(0.50f, false, true, "Speakers");

    [Theory]
    [InlineData(0.4f, 0.4f)]
    [InlineData(-0.1f, 0f)]
    [InlineData(1.5f, 1f)]
    [InlineData(float.PositiveInfinity, 1f)]
    [InlineData(float.NegativeInfinity, 0f)]
    public void ClampsToUnitRange(float input, float expected) => Assert.Equal(expected, VolumeRules.Clamp(input));

    [Fact]
    public void NaNIsIgnored()
    {
        Assert.Null(VolumeRules.Clamp(float.NaN));
        Assert.Null(VolumeRules.StepTarget(null, 0.5f, float.NaN));
    }

    [Fact]
    public void StepStartsFromPendingValueWhenThereIsOne()
    {
        Assert.Equal(0.75f, VolumeRules.StepTarget(pending: 0.70f, current: 0.20f, delta: 0.05f)!.Value, 5);
        Assert.Equal(0.25f, VolumeRules.StepTarget(pending: null, current: 0.20f, delta: 0.05f)!.Value, 5);
    }

    [Fact]
    public void StepIsClamped()
    {
        Assert.Equal(1f, VolumeRules.StepTarget(null, 0.98f, 0.05f));
        Assert.Equal(0f, VolumeRules.StepTarget(null, 0.01f, -0.02f));
    }

    [Fact]
    public void RaisingAboveZeroWhileMutedUnmutes()
    {
        Assert.True(VolumeRules.Unmutes(Muted20, 0.5f));
        Assert.Equal(Unmuted50, VolumeRules.AfterWrite(Muted20, 0.5f));
    }

    [Fact]
    public void WritingZeroWhileMutedStaysMuted()
    {
        Assert.False(VolumeRules.Unmutes(Muted20, 0f));
        Assert.Equal(Muted20 with { Volume = 0f }, VolumeRules.AfterWrite(Muted20, 0f));
    }

    [Fact]
    public void WritingWhileUnmutedNeverMutes()
    {
        Assert.False(VolumeRules.Unmutes(Unmuted50, 0f));
        Assert.Equal(Unmuted50 with { Volume = 0f }, VolumeRules.AfterWrite(Unmuted50, 0f));
    }

    [Fact]
    public void UnmuteSequenceIgnoresOurOwnStaleNotifications()
    {
        // Muted at 0.20, then SetVolume(0.50): SetMute(false) notifies with the old 0.20, then the volume write notifies 0.50.
        var state = VolumeRules.AfterWrite(Muted20, 0.50f);
        Assert.Equal(Unmuted50, state);

        var afterN1 = VolumeRules.AfterNotification(state, 0.20f, muted: false, ours: true, echo: false);
        Assert.Equal(Unmuted50, afterN1);
        Assert.False(VolumeRules.Raises(Raise.IfChanged, state, afterN1));

        var afterN2 = VolumeRules.AfterNotification(afterN1, 0.50f, muted: false, ours: true, echo: false);
        Assert.Equal(Unmuted50, afterN2);
        Assert.False(VolumeRules.Raises(Raise.IfChanged, afterN1, afterN2));
    }

    [Fact]
    public void OurNotificationsAreIgnoredEvenIfTheirMuteFlagIsStale()
    {
        // ToggleMute twice quickly: the first toggle's notification (muted) arrives after we already unmuted.
        Assert.Equal(Unmuted50, VolumeRules.AfterNotification(Unmuted50, 0.50f, muted: true, ours: true, echo: false));
    }

    [Fact]
    public void ExternalChangeComesThrough()
    {
        var next = VolumeRules.AfterNotification(Unmuted50, 0.30f, muted: true, ours: false, echo: false);
        Assert.Equal(Unmuted50 with { Volume = 0.30f, Muted = true }, next);
        Assert.True(VolumeRules.Raises(Raise.IfChanged, Unmuted50, next));
    }

    [Fact]
    public void UntaggedEchoKeepsOurVolumeButTakesMuteFlag()
    {
        var next = VolumeRules.AfterNotification(Unmuted50, 0.48f, muted: true, ours: false, echo: true);
        Assert.Equal(Unmuted50 with { Muted = true }, next);
    }

    [Fact]
    public void MidDragWritesAreSilent()
    {
        Assert.Equal(Raise.Never, VolumeRules.WriteRaise(final: false, unmute: false));
        Assert.False(VolumeRules.Raises(Raise.Never, Unmuted50, Unmuted50 with { Volume = 0.6f }));
    }

    [Fact]
    public void UnmutingMidDragWriteRaises()
    {
        var raise = VolumeRules.WriteRaise(final: false, unmute: true);
        Assert.True(VolumeRules.Raises(raise, Muted20, VolumeRules.AfterWrite(Muted20, 0.25f)));
    }

    [Fact]
    public void FinalWriteRaisesEvenWhenStateAlreadyHoldsTheValue()
    {
        // The last silent drag write already put 0.50 into State; the final write at 0.50 must still raise.
        var raise = VolumeRules.WriteRaise(final: true, unmute: false);
        Assert.Equal(Raise.Always, raise);
        Assert.True(VolumeRules.Raises(raise, Unmuted50, VolumeRules.AfterWrite(Unmuted50, 0.50f)));
    }

    [Fact]
    public void UnchangedStateDoesNotRaise() =>
        Assert.False(VolumeRules.Raises(Raise.IfChanged, Unmuted50, Unmuted50));
}
