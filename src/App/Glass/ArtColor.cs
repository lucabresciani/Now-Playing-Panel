using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;

namespace NowPlayingPanel.Glass;

/// <summary>Picks the colour the glass should borrow from a cover: saturated, mid-bright, never muddy.</summary>
internal static class ArtColor
{
    public static readonly Color Neutral = Color.FromArgb(255, 110, 120, 150);

    public static async Task<Color> FromImageAsync(byte[] encoded)
    {
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(encoded.AsBuffer());
            stream.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var transform = new BitmapTransform { ScaledWidth = 24, ScaledHeight = 24, InterpolationMode = BitmapInterpolationMode.Linear };
            var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            return Pick(data.DetachPixelData());
        }
        catch (Exception ex)
        {
            Core.Log.Warn($"Cover colour extraction failed: {ex.Message}");
            return Neutral;
        }
    }

    /// <summary>Saturation- and brightness-weighted average, then pushed into a range that reads on glass.</summary>
    internal static Color Pick(byte[] bgra)
    {
        double r = 0, g = 0, b = 0, total = 0;
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            double pb = bgra[i] / 255.0, pg = bgra[i + 1] / 255.0, pr = bgra[i + 2] / 255.0;
            double max = Math.Max(pr, Math.Max(pg, pb)), min = Math.Min(pr, Math.Min(pg, pb));
            double sat = max == 0 ? 0 : (max - min) / max;
            double w = 0.03 + sat * sat * max; // vivid pixels dominate, greys barely count
            r += pr * w; g += pg * w; b += pb * w; total += w;
        }
        if (total == 0) return Neutral;
        r /= total; g /= total; b /= total;

        // Normalise brightness so the wash is visible on dark glass but never neon.
        double m = Math.Max(r, Math.Max(g, b));
        if (m < 0.001) return Neutral;
        double k = 0.82 / m;
        return Color.FromArgb(255, ToByte(r * k), ToByte(g * k), ToByte(b * k));
    }

    private static byte ToByte(double v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);
}
