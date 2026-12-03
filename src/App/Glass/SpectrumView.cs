using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI;

namespace CoolMediaPlayer.Glass;

/// <summary>
/// The music made visible: a soft halo of light in the album's colour around the cover. Beams stand perpendicular
/// to the art's edge and turn with it through the rounded corners. The spectrum is mirrored: lows at the top
/// centre, highs at the bottom centre, both sides identical, interpolated between bands so the halo moves as one
/// continuous wave.
/// The softness is real blur: the beams are drawn once (a ShapeVisual), a live VisualSurface of them is the mask
/// of a DropShadow, and that shadow (no offset, in the beam colour) is a diffuse glow around every beam. On top,
/// the same surface shows the beams themselves, faint, so what reads is light, not spikes. No Win2D, no per-frame
/// allocation; each bar's place and angle are fixed at layout, so a frame only changes bar lengths.
/// </summary>
internal sealed class SpectrumView
{
    private const float BarWidth = 4f;   // DIP; fully rounded
    private const float Gap = 3f;        // from the art's edge to the foot of every bar
    private const float MaxBar = 17f;    // beams end 20 DIP out: inside the card padding and above the title
    private const float GlowBlur = 8f;   // DIP of blur around each beam
    private const float CoreOpacity = 0.3f; // the beams themselves: a faint line inside their own glow
    private const float Margin = Gap + MaxBar + 2 * GlowBlur; // room for the glow, so it is never clipped
    private static readonly TimeSpan FadeIn = TimeSpan.FromMilliseconds(250), FadeOut = TimeSpan.FromMilliseconds(180);

    private readonly Compositor _compositor;
    private readonly ContainerVisual _root;
    private readonly ShapeVisual _beams;
    private readonly SpriteVisual _glowHost, _cores;
    private readonly CompositionVisualSurface _surface;
    private readonly DropShadow _glow;
    private readonly CompositionSpriteShape[] _shapes;
    private readonly CompositionRoundedRectangleGeometry[] _bars;
    private readonly float[] _lengths;
    private readonly int[] _band;        // lower band each bar reads from
    private readonly float[] _blend;     // eased weight of the band above
    private readonly CompositionColorGradientStop _foot, _tip;
    private readonly CubicBezierEasingFunction _easeOut;
    private readonly float _cornerRadius;
    private Vector2 _size;

    /// <param name="host">The element the art sits in; the halo hugs its bounds.</param>
    /// <param name="cornerRadius">The art's corner radius; the halo follows it, offset by the gap.</param>
    public SpectrumView(Compositor compositor, FrameworkElement host, int bands, int bars, float cornerRadius)
    {
        _compositor = compositor;
        _cornerRadius = cornerRadius;
        _easeOut = compositor.CreateCubicBezierEasingFunction(new Vector2(0.23f, 1f), new Vector2(0.32f, 1f));

        // One gradient along each beam (drawn along +x, then rotated): the colour at the foot, clear at the tip.
        var brush = compositor.CreateLinearGradientBrush();
        brush.StartPoint = new Vector2(0, 0.5f);
        brush.EndPoint = new Vector2(1, 0.5f);
        _foot = compositor.CreateColorGradientStop(0f, Color.FromArgb(0, 255, 255, 255));
        _tip = compositor.CreateColorGradientStop(1f, Color.FromArgb(0, 255, 255, 255));
        brush.ColorStops.Add(_foot);
        brush.ColorStops.Add(_tip);

        _beams = compositor.CreateShapeVisual();
        _shapes = new CompositionSpriteShape[bars];
        _bars = new CompositionRoundedRectangleGeometry[bars];
        _lengths = new float[bars];
        _band = new int[bars];
        _blend = new float[bars];
        for (int i = 0; i < bars; i++)
        {
            var geometry = compositor.CreateRoundedRectangleGeometry();
            geometry.CornerRadius = new Vector2(BarWidth / 2);
            geometry.Offset = new Vector2(0, -BarWidth / 2); // the beam's foot sits on the shape's origin
            geometry.Size = new Vector2(0, BarWidth);         // silent: nothing at all, no ring of studs at rest
            var shape = compositor.CreateSpriteShape(geometry);
            shape.FillBrush = brush;
            _beams.Shapes.Add(shape);
            _shapes[i] = shape;
            _bars[i] = geometry;

            // Mirror: 0 at the top centre, 1 at the bottom centre, the same on both sides.
            float along = (i + 0.5f) / bars;
            float u = 1 - MathF.Abs(2 * along - 1);
            float f = u * (bands - 1);
            int lo = Math.Min((int)f, Math.Max(0, bands - 2));
            _band[i] = lo;
            _blend[i] = bands > 1 ? (1 - MathF.Cos(MathF.PI * Math.Clamp(f - lo, 0, 1))) / 2 : 0;
        }

        // The beams are drawn off-screen into a live surface. That one picture is the mask of a centred shadow (the
        // glow; its sprite draws nothing) and, faintly, the beams themselves on top.
        _surface = compositor.CreateVisualSurface();
        _surface.SourceVisual = _beams;
        var mask = compositor.CreateSurfaceBrush(_surface);
        mask.Stretch = CompositionStretch.None;
        _glow = compositor.CreateDropShadow();
        _glow.Mask = mask;
        _glow.Offset = Vector3.Zero;
        _glow.BlurRadius = GlowBlur * 2;
        _glow.Opacity = 1f;
        _glowHost = compositor.CreateSpriteVisual();
        _glowHost.Shadow = _glow;
        _cores = compositor.CreateSpriteVisual();
        _cores.Brush = mask;
        _cores.Opacity = CoreOpacity;

        _root = compositor.CreateContainerVisual();
        _root.Opacity = 0;
        _root.Offset = new Vector3(-Margin, -Margin, 0);
        _root.Children.InsertAtTop(_glowHost);
        _root.Children.InsertAtTop(_cores);
        ElementCompositionPreview.SetElementChildVisual(host, _root);

        host.SizeChanged += (_, e) => Layout(new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height));
        Layout(new Vector2((float)host.ActualWidth, (float)host.ActualHeight));
    }

    /// <summary>The beams' colour (strongest at <paramref name="footAlpha"/> where they leave the art) and their glow.</summary>
    public void SetColor(Color c, byte footAlpha)
    {
        _foot.Color = Color.FromArgb(footAlpha, c.R, c.G, c.B);
        _tip.Color = Color.FromArgb(0, c.R, c.G, c.B);
        _glow.Color = Color.FromArgb(255, c.R, c.G, c.B);
    }

    /// <summary>Band levels 0..1, lows first.</summary>
    public void Update(ReadOnlySpan<float> levels)
    {
        for (int i = 0; i < _bars.Length; i++)
        {
            int b = _band[i];
            float a = b < levels.Length ? levels[b] : 0;
            float c = b + 1 < levels.Length ? levels[b + 1] : a;
            float length = (a + (c - a) * _blend[i]) * MaxBar;
            if (MathF.Abs(length - _lengths[i]) < 0.05f) continue; // sub-pixel: leave it, spare the compositor
            _lengths[i] = length;
            _bars[i].Size = new Vector2(length, BarWidth);
        }
    }

    public void FadeTo(bool visible)
    {
        var a = _compositor.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(1f, visible ? 1f : 0f, _easeOut);
        a.Duration = visible ? FadeIn : FadeOut;
        _root.StartAnimation("Opacity", a);
    }

    /// <summary>
    /// Places every bar on the art's outline pushed out by the gap, evenly by arc length clockwise from the top
    /// centre, pointing along the outward normal. Through a corner the normal sweeps a quarter turn, so the
    /// bars fan smoothly around it.
    /// </summary>
    private void Layout(Vector2 size)
    {
        if (size.X <= 0 || size.Y <= 0 || size == _size) return;
        _size = size;
        var full = size + new Vector2(2 * Margin);
        _root.Size = _beams.Size = _glowHost.Size = _cores.Size = full;
        _surface.SourceSize = full;

        float r = MathF.Min(_cornerRadius, MathF.Min(size.X, size.Y) / 2);
        float rr = r + Gap;                    // the outline's radius once pushed out
        float w = size.X - 2 * r, h = size.Y - 2 * r; // straight runs (equal on the art and on the outline)
        float arc = MathF.PI / 2 * rr;
        float perimeter = 2 * w + 2 * h + 4 * arc;

        // Clockwise from the top centre: half top, corner, right, corner, bottom, corner, left, corner, half top.
        Span<float> runs = [w / 2, arc, h, arc, w, arc, h, arc, w / 2];
        for (int i = 0; i < _shapes.Length; i++)
        {
            float s = (i + 0.5f) / _shapes.Length * perimeter;
            int seg = 0;
            while (seg < runs.Length - 1 && s > runs[seg]) s -= runs[seg++];
            (Vector2 p, float deg) = seg switch
            {
                0 => (new Vector2(size.X / 2 + s, -Gap), -90f),
                1 => Corner(new Vector2(size.X - r, r), rr, -90f, s / arc),
                2 => (new Vector2(size.X + Gap, r + s), 0f),
                3 => Corner(new Vector2(size.X - r, size.Y - r), rr, 0f, s / arc),
                4 => (new Vector2(size.X - r - s, size.Y + Gap), 90f),
                5 => Corner(new Vector2(r, size.Y - r), rr, 90f, s / arc),
                6 => (new Vector2(-Gap, size.Y - r - s), 180f),
                7 => Corner(new Vector2(r, r), rr, 180f, s / arc),
                _ => (new Vector2(r + s, -Gap), 270f),
            };
            _shapes[i].Offset = p + new Vector2(Margin);
            _shapes[i].RotationAngleInDegrees = deg;
        }
    }

    private static (Vector2, float) Corner(Vector2 centre, float radius, float fromDeg, float t)
    {
        float deg = fromDeg + 90f * Math.Clamp(t, 0, 1);
        float rad = deg * MathF.PI / 180f;
        return (centre + radius * new Vector2(MathF.Cos(rad), MathF.Sin(rad)), deg);
    }
}
