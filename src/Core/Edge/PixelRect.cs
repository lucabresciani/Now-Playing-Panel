namespace CoolMediaPlayer.Core.Edge;

/// <summary>Physical-pixel rectangle. <see cref="Right"/> and <see cref="Bottom"/> are exclusive (Win32 RECT semantics).</summary>
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;

    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;

    /// <summary>Grows the rectangle by <paramref name="d"/> pixels on every side (negative shrinks).</summary>
    public PixelRect Inflate(int d) => new(Left - d, Top - d, Right + d, Bottom + d);
}
