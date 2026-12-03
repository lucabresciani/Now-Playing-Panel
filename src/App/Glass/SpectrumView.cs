using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI;

namespace CoolMediaPlayer.Glass;

/// <summary>
/// The music made visible: one continuous line of light in the album's colour that hugs the cover and swells
/// outward with the music, following the art's rounded corners. The spectrum is mirrored around the ring: lows at
/// the top centre, highs at the bottom centre, both sides identical, interpolated between bands so the line
/// always reads as a smooth wave. At rest it settles into a thin rim around the art.
/// <para>
/// The line is a closed polyline of short round-capped segments (no Win2D needed). Each point's position is a
/// composition expression over a property set of band levels, so a frame costs one value per band on the UI
/// thread and the compositor moves every point. The softness is real blur: the line is drawn off-screen into a
/// live VisualSurface (thick, off-screen), which masks a centred DropShadow in the same colour: the glow. On top
/// only a thin, faint thread of the line, so it reads as soft light rather than a crisp outline.
/// </para>
/// </summary>
internal sealed class SpectrumView
{
    private const float Stroke = 1.5f;      // DIP of visible line: a thread of light
    private const float GlowStroke = 6f;    // the invisible, thicker line the glow is cast from
    private const float Gap = 4f;           // the line at rest, out from the art's edge
    private const float Swell = 16f;        // furthest the wave reaches beyond that: 20 DIP from the art
    private const float GlowBlur = 8f;      // DIP of blur around the line
    private const float CoreOpacity = 0.35f; // the thread, faint inside its glow: no crisp outline
    private const int SmoothPasses = 3;
    private const float Margin = Gap + Swell + 2 * GlowBlur + GlowStroke;
    private static readonly TimeSpan FadeIn = TimeSpan.FromMilliseconds(250), FadeOut = TimeSpan.FromMilliseconds(180);

    private readonly Compositor _compositor;
    private readonly ContainerVisual _root;
    private readonly ShapeVisual _line, _halo;
    private readonly SpriteVisual _glowHost;
    private readonly CompositionVisualSurface _surface;
    private readonly DropShadow _glow;
    private readonly CompositionColorBrush _ink;
    private readonly CompositionLineGeometry[] _segments;
    private readonly CompositionPropertySet _levels;
    private readonly ExpressionAnimation _point;
    private readonly string[] _bandNames;
    private readonly float[] _sent, _shape, _scratch;
    private readonly int[] _band;          // lower band each point reads from
    private readonly float[] _blend;       // eased weight of the band above
    private readonly CubicBezierEasingFunction _easeOut;
    private readonly float _cornerRadius;
    private Vector2 _size;

    /// <param name="host">The element the art sits in; the line hugs its bounds.</param>
    /// <param name="points">Points around the ring; more is smoother.</param>
    /// <param name="cornerRadius">The art's corner radius; the line follows it, offset by the gap.</param>
    public SpectrumView(Compositor compositor, FrameworkElement host, int bands, int points, float cornerRadius)
    {
        _compositor = compositor;
        _cornerRadius = cornerRadius;
        _easeOut = compositor.CreateCubicBezierEasingFunction(new Vector2(0.23f, 1f), new Vector2(0.32f, 1f));

        _levels = compositor.CreatePropertySet();
        _bandNames = new string[bands];
        _sent = new float[bands];
        _shape = new float[bands];
        _scratch = new float[bands];
        for (int b = 0; b < bands; b++)
        {
            _bandNames[b] = "b" + b;
            _levels.InsertScalar(_bandNames[b], 0f);
        }

        // Mirror: 0 at the top centre, 1 at the bottom centre, the same on both sides.
        _band = new int[points];
        _blend = new float[points];
        for (int i = 0; i < points; i++)
        {
            float along = (float)i / points;
            float u = 1 - MathF.Abs(2 * along - 1);
            float f = u * (bands - 1);
            int lo = Math.Min((int)f, Math.Max(0, bands - 2));
            _band[i] = lo;
            _blend[i] = bands > 1 ? (1 - MathF.Cos(MathF.PI * Math.Clamp(f - lo, 0, 1))) / 2 : 0;
        }

        // One template for every point: its place at rest, pushed out along its normal by the blended level of its
        // two bands. Expression and parameters are captured when an animation starts, so one object serves all.
        _point = compositor.CreateExpressionAnimation("Base");
        _point.SetReferenceParameter("p", _levels);
        _point.SetScalarParameter("Swell", Swell);

        _ink = compositor.CreateColorBrush(Color.FromArgb(0, 255, 255, 255));
        // Each segment's geometry is drawn twice: thin in the visible line, thick in the off-screen halo.
        _line = compositor.CreateShapeVisual();
        _line.Opacity = CoreOpacity;
        _halo = compositor.CreateShapeVisual();
        _segments = new CompositionLineGeometry[points];
        for (int i = 0; i < points; i++)
        {
            var segment = compositor.CreateLineGeometry();
            _line.Shapes.Add(Stroked(segment, Stroke, CompositionStrokeCap.Flat)); // flat: joints do not overlap into beads
            _halo.Shapes.Add(Stroked(segment, GlowStroke, CompositionStrokeCap.Round));
            _segments[i] = segment;
        }

        CompositionSpriteShape Stroked(CompositionGeometry geometry, float thickness, CompositionStrokeCap cap)
        {
            var shape = compositor.CreateSpriteShape(geometry);
            shape.StrokeBrush = _ink;
            shape.StrokeThickness = thickness;
            shape.StrokeStartCap = shape.StrokeEndCap = cap;
            return shape;
        }

        // The thick halo is drawn off-screen into a live surface that masks a centred shadow: the glow (its sprite
        // draws nothing). The thin line sits on top of it.
        _surface = compositor.CreateVisualSurface();
        _surface.SourceVisual = _halo;
        var picture = compositor.CreateSurfaceBrush(_surface);
        picture.Stretch = CompositionStretch.None;
        _glow = compositor.CreateDropShadow();
        _glow.Mask = picture;
        _glow.Offset = Vector3.Zero;
        _glow.BlurRadius = GlowBlur * 2;
        _glowHost = compositor.CreateSpriteVisual();
        _glowHost.Shadow = _glow;

        _root = compositor.CreateContainerVisual();
        _root.Opacity = 0;
        _root.Offset = new Vector3(-Margin, -Margin, 0);
        _root.Children.InsertAtTop(_glowHost);
        _root.Children.InsertAtTop(_line);
        ElementCompositionPreview.SetElementChildVisual(host, _root);

        host.SizeChanged += (_, e) => Layout(new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height));
        Layout(new Vector2((float)host.ActualWidth, (float)host.ActualHeight));
    }

    /// <summary>The line's colour, and its glow's.</summary>
    public void SetColor(Color c)
    {
        _ink.Color = Color.FromArgb(255, c.R, c.G, c.B);
        _glow.Color = Color.FromArgb(255, c.R, c.G, c.B);
    }

    /// <summary>
    /// Band levels 0..1, lows first. The compositor moves the line from these. Neighbouring bands are first
    /// blended (two passes of a 1-2-1 kernel), so the wave flows in broad swells rather than small ripples.
    /// </summary>
    public void Update(ReadOnlySpan<float> levels)
    {
        int n = _bandNames.Length;
        for (int b = 0; b < n; b++) _shape[b] = b < levels.Length ? levels[b] : 0;
        for (int pass = 0; pass < SmoothPasses; pass++)
        {
            for (int b = 0; b < n; b++)
                _scratch[b] = (_shape[Math.Max(b - 1, 0)] + 2 * _shape[b] + _shape[Math.Min(b + 1, n - 1)]) / 4;
            Array.Copy(_scratch, _shape, n);
        }
        for (int b = 0; b < n; b++)
        {
            float v = _shape[b];
            if (MathF.Abs(v - _sent[b]) < 0.003f) continue; // sub-pixel: spare the compositor
            _sent[b] = v;
            _levels.InsertScalar(_bandNames[b], v);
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
    /// Spaces the points evenly by arc length around the art's outline (pushed out by the gap), clockwise from the
    /// top centre, each with its outward normal; through a corner the normal sweeps a quarter turn. Segment i runs
    /// from point i to point i + 1, closing the ring.
    /// </summary>
    private void Layout(Vector2 size)
    {
        if (size.X <= 0 || size.Y <= 0 || size == _size) return;
        _size = size;
        var full = size + new Vector2(2 * Margin);
        _root.Size = _line.Size = _halo.Size = _glowHost.Size = full;
        _surface.SourceSize = full;

        float r = MathF.Min(_cornerRadius, MathF.Min(size.X, size.Y) / 2);
        float rr = r + Gap;
        float w = size.X - 2 * r, h = size.Y - 2 * r;
        float arc = MathF.PI / 2 * rr;
        float perimeter = 2 * w + 2 * h + 4 * arc;
        float[] runs = [w / 2, arc, h, arc, w, arc, h, arc, w / 2]; // clockwise from the top centre

        int n = _segments.Length;
        for (int i = 0; i < n; i++)
        {
            Aim(i, "Start");
            Aim((i + 1) % n, "End", _segments[i]);
        }

        void Aim(int point, string property, CompositionLineGeometry? target = null)
        {
            float s = (float)point / n * perimeter;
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
            float rad = deg * MathF.PI / 180f;
            _point.SetVector2Parameter("Base", p + new Vector2(Margin));
            _point.SetVector2Parameter("Normal", new Vector2(MathF.Cos(rad), MathF.Sin(rad)));
            _point.SetScalarParameter("W", _blend[point]);
            _point.Expression = $"Base + Normal * ((p.{_bandNames[_band[point]]} * (1 - W) + p.{_bandNames[Math.Min(_band[point] + 1, _bandNames.Length - 1)]} * W) * Swell)";
            (target ?? _segments[point]).StartAnimation(property, _point);
        }
    }

    private static (Vector2, float) Corner(Vector2 centre, float radius, float fromDeg, float t)
    {
        float deg = fromDeg + 90f * Math.Clamp(t, 0, 1);
        float rad = deg * MathF.PI / 180f;
        return (centre + radius * new Vector2(MathF.Cos(rad), MathF.Sin(rad)), deg);
    }
}
