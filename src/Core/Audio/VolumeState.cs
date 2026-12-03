namespace CoolMediaPlayer.Core.Audio;

/// <summary>Snapshot of the system master volume. <paramref name="Volume"/> is a 0..1 scalar.</summary>
public readonly record struct VolumeState(float Volume, bool Muted, bool Available, string? DeviceName);
