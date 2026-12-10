using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace NowPlayingPanel.Glass;

/// <summary>
/// The panel's silhouette: a sheet of glass growing out of the right screen edge. Its left corners are Apple-style
/// continuous corners (the curvature ramps up instead of jumping from straight to a circle), and where the sheet
/// meets the screen edge it flares into it with a concave fillet, so it reads as part of the edge, not a card
/// parked next to it.
/// Coordinates are DIPs in the silhouette's box: x from 0 to <see cref="Width"/> (the right side is the screen
/// edge), y from 0 to <see cref="Height"/>; the body spans y = <see cref="Flare"/> .. Flare + BodyHeight.
/// </summary>
internal sealed class PanelShape(double width, double bodyHeight, double radius, double flare)
{
    public double Width { get; } = width;
    public double BodyHeight { get; } = bodyHeight;
    public double Radius { get; } = radius;
    public double Flare { get; } = flare;
    public double Height => BodyHeight + 2 * Flare;

    // Continuous ("squircle") corner, as UIKit draws it: three cubic Béziers spanning 1.5287 r along each edge,
    // symmetric about the diagonal. Pairs are (along the edge the corner leaves, along the edge it joins), in units of r.
    private static readonly (double U, double V)[] Corner =
    [
        (1.52866483, 0),
        (1.08849323, 0), (0.86840689, 0), (0.66993427, 0.06549600),
        (0.37046091, 0.16260561), (0.16260561, 0.37046091), (0.06549600, 0.66993427),
        (0, 0.86840689), (0, 1.08849323), (0, 1.52866483),
    ];

    /// <summary>
    /// Where strokes stop on a fillet, measured round its arc from the screen edge. Right at the edge the arc runs
    /// along the screen's last pixel column, and a line drawn there reads as a seam; stopping short lets the glass
    /// thin out into the edge on its own.
    /// </summary>
    private const double StrokeTipAngle = Math.PI / 6;

    /// <summary>The fill outline (closed along the screen edge).</summary>
    public PathGeometry Fill() => Build(0, closed: true);

    /// <summary>
    /// The outline moved <paramref name="inset"/> DIPs into the glass and left open along the screen edge: the
    /// centre line of a stroke of width 2 × inset that sits just inside the edge.
    /// </summary>
    public PathGeometry Stroke(double inset) => Build(inset, closed: false);

    private PathGeometry Build(double d, bool closed)
    {
        double w = Width, f = Flare, top = f + d, bottom = f + BodyHeight - d, left = d, r = Math.Max(0, Radius - d);
        double fr = f + d, tip = closed ? 0 : StrokeTipAngle;
        double tipX = w - f + fr * Math.Cos(tip), tipY = fr * Math.Sin(tip);
        var fig = new PathFigure { StartPoint = new Point(tipX, tipY), IsClosed = closed, IsFilled = closed };

        // Top flare: a concave quarter circle centred on the screen edge's row above the body.
        fig.Segments.Add(Arc(new Point(w - f, top), fr));
        fig.Segments.Add(Line(left + Corner[0].U * r, top));
        AddCorner(fig, left, top, r, sx: 1, sy: 1, fromTopOrBottom: true);
        fig.Segments.Add(Line(left, bottom - Corner[0].U * r));
        AddCorner(fig, left, bottom, r, sx: 1, sy: -1, fromTopOrBottom: false);
        fig.Segments.Add(Line(w - f, bottom));
        // Bottom flare, mirrored.
        fig.Segments.Add(Arc(new Point(tipX, Height - tipY), fr));

        var geometry = new PathGeometry();
        geometry.Figures.Add(fig);
        return geometry;
    }

    /// <summary>
    /// Adds a continuous corner at (cx, cy). sx/sy point from the corner into the glass. When
    /// <paramref name="fromTopOrBottom"/> the path arrives along the horizontal edge and leaves down/up the vertical one.
    /// </summary>
    private static void AddCorner(PathFigure fig, double cx, double cy, double r, int sx, int sy, bool fromTopOrBottom)
    {
        // The table runs from the arrival edge to the departure edge: (along arrival, along departure).
        Point P(int i)
        {
            var (u, v) = Corner[i];
            return fromTopOrBottom
                ? new Point(cx + sx * u * r, cy + sy * v * r)  // arrive along the horizontal edge
                : new Point(cx + sx * v * r, cy + sy * u * r); // arrive along the vertical edge
        }
        for (int i = 1; i < Corner.Length; i += 3)
            fig.Segments.Add(new BezierSegment { Point1 = P(i), Point2 = P(i + 1), Point3 = P(i + 2) });
    }

    private static LineSegment Line(double x, double y) => new() { Point = new Point(x, y) };

    private static ArcSegment Arc(Point to, double radius) =>
        new() { Point = to, Size = new Size(radius, radius), SweepDirection = SweepDirection.Clockwise };
}
