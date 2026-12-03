using CoolMediaPlayer.Core.Audio;

public class VolumeWriteGateTests
{
    private long now = 1_000;
    private readonly VolumeWriteGate gate;

    public VolumeWriteGateTests() => gate = new VolumeWriteGate(() => now);

    [Fact]
    public void FirstWriteIsImmediate()
    {
        Assert.Equal(0.4f, gate.Submit(0.4f, final: false));
        Assert.Null(gate.Pending);
        Assert.Equal(Timeout.Infinite, gate.MillisecondsUntilDue());
    }

    [Fact]
    public void WritesInsideIntervalAreDeferredAndLatestWins()
    {
        gate.Submit(0.1f, final: false);
        now += 5;
        Assert.Null(gate.Submit(0.2f, final: false));
        Assert.Null(gate.Submit(0.3f, final: false));
        Assert.Equal(0.3f, gate.Pending);
        Assert.Equal(11, gate.MillisecondsUntilDue());

        now += 10;
        Assert.Null(gate.TakeDue());

        now += 1;
        Assert.Equal(0, gate.MillisecondsUntilDue());
        Assert.Equal(0.3f, gate.TakeDue());
        Assert.Null(gate.TakeDue());
        Assert.Equal(Timeout.Infinite, gate.MillisecondsUntilDue());
    }

    [Fact]
    public void WriteAfterIntervalIsImmediate()
    {
        gate.Submit(0.1f, final: false);
        now += VolumeWriteGate.ThrottleMs;
        Assert.Equal(0.2f, gate.Submit(0.2f, final: false));
    }

    [Fact]
    public void FinalWritesImmediatelyAndDropsPending()
    {
        gate.Submit(0.1f, final: false);
        now += 1;
        gate.Submit(0.2f, final: false);
        Assert.Equal(0.25f, gate.Submit(0.25f, final: true));
        Assert.Null(gate.Pending);
        Assert.Null(gate.TakeDue());
    }

    [Fact]
    public void FinalRestartsThrottleInterval()
    {
        gate.Submit(0.5f, final: true);
        now += 1;
        Assert.Null(gate.Submit(0.6f, final: false));
    }

    [Fact]
    public void EchoWithinToleranceAndWindow()
    {
        gate.Submit(0.5f, final: false);
        now += 100;
        Assert.True(gate.IsEcho(0.5f));
        Assert.True(gate.IsEcho(0.504f));
        Assert.True(gate.IsEcho(0.496f));
        Assert.False(gate.IsEcho(0.507f));
        Assert.False(gate.IsEcho(0.49f));
    }

    [Fact]
    public void EchoExpiresAfterWindow()
    {
        gate.Submit(0.5f, final: true);
        now += VolumeWriteGate.EchoWindowMs;
        Assert.True(gate.IsEcho(0.5f));
        now += 1;
        Assert.False(gate.IsEcho(0.5f));
    }

    [Fact]
    public void LateEchoOfEarlierDragWriteIsRecognised()
    {
        // A drag writes 0.30, 0.32, 0.34; the device's notification for 0.30 arrives last.
        foreach (var v in new[] { 0.30f, 0.32f, 0.34f })
        {
            gate.Submit(v, final: false);
            now += VolumeWriteGate.ThrottleMs;
        }
        Assert.True(gate.IsEcho(0.30f));
        Assert.False(gate.IsEcho(0.40f));
    }

    [Fact]
    public void DeferredValueIsNotAnEchoUntilWritten()
    {
        gate.Submit(0.1f, final: false);
        now += 1;
        gate.Submit(0.9f, final: false);
        Assert.False(gate.IsEcho(0.9f));

        now += VolumeWriteGate.ThrottleMs;
        gate.TakeDue();
        Assert.True(gate.IsEcho(0.9f));
    }
}
