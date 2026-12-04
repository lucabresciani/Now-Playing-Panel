namespace NowPlayingPanel.Core.Audio;

/// <summary>When <see cref="VolumeService"/> raises <see cref="VolumeService.Changed"/> after updating its state.</summary>
internal enum Raise
{
    Never,
    IfChanged,
    Always,
}

/// <summary>
/// The pure state decisions behind <see cref="VolumeService"/>, kept apart from Core Audio so they can be
/// unit-tested without touching a real device.
/// </summary>
internal static class VolumeRules
{
    /// <summary>Clamps to 0..1; null for NaN, which callers ignore.</summary>
    public static float? Clamp(float value) => float.IsNaN(value) ? null : Math.Clamp(value, 0f, 1f);

    /// <summary>Steps from the value still waiting to be written, if any, so quick repeated steps accumulate.</summary>
    public static float? StepTarget(float? pending, float current, float delta) => Clamp((pending ?? current) + delta);

    /// <summary>Raising the volume above 0 while muted also unmutes.</summary>
    public static bool Unmutes(VolumeState current, float value) => current.Muted && value > 0;

    public static VolumeState AfterWrite(VolumeState current, float value) =>
        current with { Volume = value, Muted = current.Muted && !Unmutes(current, value) };

    /// <summary>
    /// Mid-drag writes stay silent so the slider is never pushed to an older value; an unmute is always
    /// visible, and a final write always raises so the UI sees where a drag ended even if State already
    /// holds that value from a silent write.
    /// </summary>
    public static Raise WriteRaise(bool final, bool unmute) =>
        final ? Raise.Always : unmute ? Raise.IfChanged : Raise.Never;

    /// <summary>
    /// Merges a device notification. Notifications tagged with our event context are ignored: State already
    /// holds what we wrote, and they can carry stale values (SetMute reports the volume from before the
    /// volume write that follows it). An untagged notification flagged as an <paramref name="echo"/> of a
    /// recent write (see <see cref="VolumeWriteGate.IsEcho"/>) keeps our volume but still takes the mute flag.
    /// </summary>
    public static VolumeState AfterNotification(VolumeState current, float volume, bool muted, bool ours, bool echo) =>
        ours ? current : current with { Volume = echo ? current.Volume : volume, Muted = muted };

    public static bool Raises(Raise raise, VolumeState previous, VolumeState next) =>
        raise == Raise.Always || (raise == Raise.IfChanged && previous != next);
}
