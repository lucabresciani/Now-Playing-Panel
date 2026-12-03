namespace CoolMediaPlayer.Core.Audio;

/// <summary>
/// Throttles volume writes to ~60 Hz (the latest value always gets written) and recognises
/// device notifications that merely echo a value we wrote recently.
/// Not thread-safe: <see cref="VolumeService"/> only uses it from its worker thread.
/// </summary>
internal sealed class VolumeWriteGate(Func<long> nowMs)
{
    public const long ThrottleMs = 16;
    public const long EchoWindowMs = 300;
    public const float EchoTolerance = 0.005f;

    private readonly Queue<(float Value, long At)> recentWrites = new();
    private long? lastWriteAt;

    /// <summary>A throttled value still waiting to be written.</summary>
    public float? Pending { get; private set; }

    /// <summary>Returns the value to write now, or null if it was deferred (see <see cref="TakeDue"/>).</summary>
    public float? Submit(float value, bool final)
    {
        var now = nowMs();
        if (final || lastWriteAt is not { } last || now - last >= ThrottleMs)
        {
            Pending = null;
            return Record(value, now);
        }
        Pending = value;
        return null;
    }

    /// <summary>Returns the deferred value once its throttle interval has elapsed.</summary>
    public float? TakeDue()
    {
        if (Pending is not { } value || MillisecondsUntilDue() > 0)
            return null;
        Pending = null;
        return Record(value, nowMs());
    }

    /// <summary><see cref="Timeout.Infinite"/> when nothing is pending.</summary>
    public int MillisecondsUntilDue() => Pending is null
        ? Timeout.Infinite
        : (int)Math.Max(0, (lastWriteAt ?? 0) + ThrottleMs - nowMs());

    /// <summary>True if <paramref name="value"/> matches something we wrote within the echo window.</summary>
    public bool IsEcho(float value)
    {
        Prune(nowMs());
        foreach (var (written, _) in recentWrites)
            if (Math.Abs(written - value) <= EchoTolerance)
                return true;
        return false;
    }

    private float Record(float value, long now)
    {
        lastWriteAt = now;
        recentWrites.Enqueue((value, now));
        Prune(now);
        return value;
    }

    private void Prune(long now)
    {
        while (recentWrites.Count > 0 && now - recentWrites.Peek().At > EchoWindowMs)
            recentWrites.Dequeue();
    }
}
