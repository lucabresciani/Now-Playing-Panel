using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI;

namespace CoolMediaPlayer.Glass;

/// <summary>
/// The music made visible, in the spirit of the big layered visualizers but quieter: translucent waves of the
/// album's one colour stacked around the cover, each wider and fainter than the one in front and trailing it by a
/// few frames, so they deepen toward the art and their edges ripple as the music moves. While it plays the cover steps back to 80 % to give the waves room,
/// and pulses with the kick; the waves stay attached to its edge. They follow the art's rounded corners, and the
/// spectrum is mirrored (lows at the top centre, highs at the bottom centre).
/// <para>
/// A wave is a ring of overlapping round-ended bars, each on the outward normal and wider than the spacing, so
/// together they read as one filled shape with a smooth edge (no Win2D). Every bar's length and place are
/// composition expressions over property sets (band levels per layer; the art's scale), so a frame writes a few
/// numbers on the UI thread and the compositor shapes everything.
/// </para>
/// </summary>
internal sealed class SpectrumView
{
    public const int Layers = 4;            // back to front: [0] widest and faintest ... [3] closest and densest
    private const float Sink = 8f;          // bars start under the art (hidden by it), so the fill meets its edge
    private const float Swell = 24f;        // full level, front layer
    private const float BarWidth = 9f;      // wider than the spacing: neighbours merge into one filled wave
    private const int DelayFrames = 3;      // each layer behind trails the one in front by this many frames
    private const int SmoothPasses = 2;
    private const float CornerShare = 70f;  // DIP of the ring's bar budget each corner gets
    private const float PlayingFit = 0.8f;  // the art's scale while the waves run
    private const float PulseScale = 0.05f; // and how much more it grows at a full kick
    private static readonly float[] LayerGain = [1.25f, 0.95f, 0.68f, 0.42f]; // spread apart: the colour fades outward in steps
    private static readonly float[] LayerRest = [4f, 3f, 2f, 1f];             // a hairline at silence
    private static readonly float[] LayerAlpha = [0.1f, 0.15f, 0.22f, 0.32f]; // one colour; overlaps deepen it toward the art
    private const float Margin = 4f + Swell * 1.3f + BarWidth;
    private static readonly TimeSpan FadeIn = TimeSpan.FromMilliseconds(250), FadeOut = TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan Refit = TimeSpan.FromMilliseconds(450);

    private readonly Compositor _compositor;
    private readonly ContainerVisual _root;
    private readonly ShapeVisual[] _waves = new ShapeVisual[Layers];
    private readonly SpriteVisual[] _flats = new SpriteVisual[Layers]; // each wave as one flat picture, made translucent
    private readonly CompositionVisualSurface[] _pictures = new CompositionVisualSurface[Layers];
    private readonly CompositionColorBrush _ink;
    private readonly CompositionSpriteShape[][] _shapes = new CompositionSpriteShape[Layers][];
    private readonly CompositionPropertySet[] _levels = new CompositionPropertySet[Layers];
    private readonly CompositionPropertySet _art;   // fit (0.8 playing / 1 at rest) and bass (the kick)
    private readonly ExpressionAnimation _place;
    private readonly string[] _bandNames;
    private readonly float[][] _history;    // recent smoothed frames, newest at _head
    private readonly float[][] _sent;       // last value written per layer and band
    private readonly float[] _scratch;
    private readonly int[] _band;           // lower band each bar reads from
    private readonly float[] _blend;        // eased weight of the band above
    private readonly CubicBezierEasingFunction _easeOut;
    private readonly float _cornerRadius;
    private int _head;
    private float _sentBass;
    private Vector2 _size;

    /// <param name="host">Where the waves are drawn: behind the art, in the element that holds it.</param>
    /// <param name="art">What steps back and pulses: the art and its shadow (each centred on the host).</param>
    /// <param name="points">Bars per wave; more is smoother.</param>
    /// <param name="cornerRadius">The art's corner radius; the waves follow it.</param>
    public SpectrumView(Compositor compositor, FrameworkElement host, IReadOnlyList<FrameworkElement> art,
                        int bands, int points, float cornerRadius)
    {
        _compositor = compositor;
        _cornerRadius = cornerRadius;
        _easeOut = compositor.CreateCubicBezierEasingFunction(new Vector2(0.23f, 1f), new Vector2(0.32f, 1f));

        _bandNames = new string[bands];
        for (int b = 0; b < bands; b++) _bandNames[b] = "b" + b;
        _history = new float[(Layers - 1) * DelayFrames + 1][];
        for (int h = 0; h < _history.Length; h++) _history[h] = new float[bands];
        _sent = new float[Layers][];
        _scratch = new float[bands];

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

        // The art's scale: fit eases between rest and playing, bass is the kick on top of it.
        _art = compositor.CreatePropertySet();
        _art.InsertScalar("fit", 1f);
        _art.InsertScalar("bass", 0f);
        const string artScale = "(a.fit * (1 + a.bass * K))";
        var scale = compositor.CreateExpressionAnimation($"Vector3({artScale}, {artScale}, 1)");
        scale.SetReferenceParameter("a", _art);
        scale.SetScalarParameter("K", PulseScale);
        foreach (var element in art)
        {
            var visual = ElementCompositionPreview.GetElementVisual(element);
            visual.StartAnimation("Scale", scale);
            element.SizeChanged += (_, e) => visual.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
            visual.CenterPoint = new Vector3((float)element.ActualWidth / 2, (float)element.ActualHeight / 2, 0);
        }

        // Each bar's foot rides the scaled art's edge; its length is its layer's blended level.
        _place = compositor.CreateExpressionAnimation($"C + (P - C) * {artScale}");
        _place.SetReferenceParameter("a", _art);
        _place.SetScalarParameter("K", PulseScale);
        var length = compositor.CreateExpressionAnimation("Base");
        length.SetScalarParameter("Width", BarWidth);

        _ink = compositor.CreateColorBrush(Color.FromArgb(0, 255, 255, 255));
        _root = compositor.CreateContainerVisual();
        _root.Opacity = 0;
        _root.Offset = new Vector3(-Margin, -Margin, 0);
        for (int k = 0; k < Layers; k++)
        {
            _levels[k] = compositor.CreatePropertySet();
            foreach (var name in _bandNames) _levels[k].InsertScalar(name, 0f);
            _sent[k] = new float[bands];
            _waves[k] = compositor.CreateShapeVisual();
            _shapes[k] = new CompositionSpriteShape[points];
            length.SetReferenceParameter("p", _levels[k]);
            length.SetScalarParameter("Base", Sink + LayerRest[k]);
            length.SetScalarParameter("Gain", Swell * LayerGain[k]);
            for (int i = 0; i < points; i++)
            {
                var geometry = compositor.CreateRoundedRectangleGeometry();
                geometry.CornerRadius = new Vector2(BarWidth / 2);
                geometry.Offset = new Vector2(0, -BarWidth / 2); // the bar's foot sits on the shape's origin
                var shape = compositor.CreateSpriteShape(geometry);
                shape.FillBrush = _ink;
                _waves[k].Shapes.Add(shape);
                _shapes[k][i] = shape;

                length.SetScalarParameter("W", _blend[i]);
                string lo = _bandNames[_band[i]], hi = _bandNames[Math.Min(_band[i] + 1, bands - 1)];
                length.Expression = $"Vector2(Base + (p.{lo} * (1 - W) + p.{hi} * W) * Gain, Width)";
                geometry.StartAnimation("Size", length);
            }
            // The bars of one wave overlap; they are drawn opaque, off-screen, into one live picture, and only that
            // picture is translucent, so the wave is even (no darker seams where bars overlap).
            _pictures[k] = compositor.CreateVisualSurface();
            _pictures[k].SourceVisual = _waves[k];
            var picture = compositor.CreateSurfaceBrush(_pictures[k]);
            picture.Stretch = CompositionStretch.None;
            _flats[k] = compositor.CreateSpriteVisual();
            _flats[k].Brush = picture;
            _flats[k].Opacity = LayerAlpha[k];
            _root.Children.InsertAtTop(_flats[k]); // [0] at the back
        }
        ElementCompositionPreview.SetElementChildVisual(host, _root);

        host.SizeChanged += (_, e) => Layout(new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height));
        Layout(new Vector2((float)host.ActualWidth, (float)host.ActualHeight));
    }

    /// <summary>The one colour of every wave; each wave's translucency is fixed, so they deepen where they overlap.</summary>
    public void SetColor(Color c) => _ink.Color = Color.FromArgb(255, c.R, c.G, c.B);

    /// <summary>
    /// Band levels 0..1, lows first. Neighbouring bands are blended so the waves swell broadly; the front wave gets
    /// this frame, each wave behind it an older one, and the art pulses with the lowest bands.
    /// </summary>
    public void Update(ReadOnlySpan<float> levels)
    {
        int n = _bandNames.Length;
        _head = (_head + 1) % _history.Length;
        var frame = _history[_head];
        for (int b = 0; b < n; b++) frame[b] = b < levels.Length ? levels[b] : 0;
        for (int pass = 0; pass < SmoothPasses; pass++)
        {
            for (int b = 0; b < n; b++)
                _scratch[b] = (frame[Math.Max(b - 1, 0)] + 2 * frame[b] + frame[Math.Min(b + 1, n - 1)]) / 4;
            Array.Copy(_scratch, frame, n);
        }

        for (int k = 0; k < Layers; k++)
        {
            int age = (Layers - 1 - k) * DelayFrames;
            var source = _history[(_head - age + _history.Length) % _history.Length];
            for (int b = 0; b < n; b++)
            {
                if (MathF.Abs(source[b] - _sent[k][b]) < 0.003f) continue; // sub-pixel: spare the compositor
                _sent[k][b] = source[b];
                _levels[k].InsertScalar(_bandNames[b], source[b]);
            }
        }

        // The kick: the loudest of the lowest bands, squared so only real hits move the art.
        float bass = 0;
        for (int b = 0; b < Math.Min(4, levels.Length); b++) bass = MathF.Max(bass, levels[b]);
        bass *= bass;
        if (MathF.Abs(bass - _sentBass) >= 0.003f)
        {
            _sentBass = bass;
            _art.InsertScalar("bass", bass);
        }
    }

    /// <summary>Shows the waves (the art steps back to make room) or hides them (the art returns to full size).</summary>
    public void FadeTo(bool visible)
    {
        var a = _compositor.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(1f, visible ? 1f : 0f, _easeOut);
        a.Duration = visible ? FadeIn : FadeOut;
        _root.StartAnimation("Opacity", a);

        var fit = _compositor.CreateScalarKeyFrameAnimation();
        fit.InsertKeyFrame(1f, visible ? PlayingFit : 1f, _easeOut);
        fit.Duration = Refit;
        _art.StartAnimation("fit", fit);
        if (!visible)
        {
            _sentBass = 0;
            _art.InsertScalar("bass", 0f); // the art settles with the waves, whatever the last frame said
        }
    }

    /// <summary>
    /// Places every bar on the art's outline (sunk under the art), by arc length clockwise from the top centre (corners
    /// weighted up), pointing along the outward normal; through a corner the normal sweeps a quarter turn. The feet are
    /// then scaled with the art about its centre, by expression.
    /// </summary>
    private void Layout(Vector2 size)
    {
        if (size.X <= 0 || size.Y <= 0 || size == _size) return;
        _size = size;
        var full = size + new Vector2(2 * Margin);
        _root.Size = full;
        foreach (var wave in _waves) wave.Size = full;
        foreach (var flat in _flats) flat.Size = full;
        foreach (var picture in _pictures) picture.SourceSize = full;
        _place.SetVector2Parameter("C", size / 2 + new Vector2(Margin));

        float r = MathF.Min(_cornerRadius, MathF.Min(size.X, size.Y) / 2);
        float rr = MathF.Max(r - Sink, 0);   // the feet: inside the art, under it
        float inset = r - rr;
        float w = size.X - 2 * r, h = size.Y - 2 * r;
        // Corners get far more bars than their arc length: the normal turns 90 degrees there, so long bars fan
        // apart and would show as separate rays unless they are dense.
        float arc = MathF.Max(MathF.PI / 2 * rr, CornerShare);
        float perimeter = 2 * w + 2 * h + 4 * arc;
        float[] runs = [w / 2, arc, h, arc, w, arc, h, arc, w / 2];

        int n = _band.Length;
        for (int i = 0; i < n; i++)
        {
            float s = (float)i / n * perimeter;
            int seg = 0;
            while (seg < runs.Length - 1 && s > runs[seg]) s -= runs[seg++];
            (Vector2 p, float deg) = seg switch
            {
                0 => (new Vector2(size.X / 2 + s, inset), -90f),
                1 => Corner(new Vector2(size.X - r, r), rr, -90f, s / arc),
                2 => (new Vector2(size.X - inset, r + s), 0f),
                3 => Corner(new Vector2(size.X - r, size.Y - r), rr, 0f, s / arc),
                4 => (new Vector2(size.X - r - s, size.Y - inset), 90f),
                5 => Corner(new Vector2(r, size.Y - r), rr, 90f, s / arc),
                6 => (new Vector2(inset, size.Y - r - s), 180f),
                7 => Corner(new Vector2(r, r), rr, 180f, s / arc),
                _ => (new Vector2(r + s, inset), 270f),
            };
            _place.SetVector2Parameter("P", p + new Vector2(Margin));
            foreach (var layer in _shapes)
            {
                layer[i].RotationAngleInDegrees = deg;
                layer[i].StartAnimation("Offset", _place);
            }
        }
    }

    private static (Vector2, float) Corner(Vector2 centre, float radius, float fromDeg, float t)
    {
        float deg = fromDeg + 90f * Math.Clamp(t, 0, 1);
        float rad = deg * MathF.PI / 180f;
        return (centre + radius * new Vector2(MathF.Cos(rad), MathF.Sin(rad)), deg);
    }
}
