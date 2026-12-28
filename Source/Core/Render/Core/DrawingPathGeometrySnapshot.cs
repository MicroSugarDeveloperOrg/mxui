namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Immutable, platform-independent flattened geometry derived from a <see cref="DrawingPath"/>.
/// A snapshot contains only managed data and may be read concurrently or reused across frames.
/// </summary>
public sealed class DrawingPathGeometrySnapshot
{
    private readonly DrawingPathHitTest.FlattenedPathData geometry;
    private DrawingStrokeStyle? outlineStyle;
    private DrawingPathGeometrySnapshot? outline;

    internal DrawingPathGeometrySnapshot(DrawingPath path, double flatteningTolerance,
        int maximumSegments)
    {
        FlatteningTolerance = flatteningTolerance;
        Bounds = path.Bounds;
        geometry = DrawingPathHitTest.CreateGeometryData(
            DrawingPathHitTest.Flatten(path.Commands, flatteningTolerance, maximumSegments));
        Length = geometry.Length;
        SegmentCount = geometry.Segments.Count;
    }

    /// <summary>The logical-coordinate tolerance used to flatten cubic curves.</summary>
    public double FlatteningTolerance { get; }

    /// <summary>
    /// Exact bounds of the source path, including cubic extrema, or <c>null</c> for an empty path.
    /// These bounds are not approximated from the flattened line segments.
    /// </summary>
    public Rect? Bounds { get; }

    /// <summary>Total length of non-degenerate flattened segments.</summary>
    public double Length { get; }

    /// <summary>Number of non-degenerate line segments stored by this snapshot.</summary>
    public int SegmentCount { get; }

    public bool FillContains(Point point, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        ValidatePoint(point);
        if (fillRule != DrawingFillRule.NonZero && fillRule != DrawingFillRule.EvenOdd)
            throw new ArgumentOutOfRangeException(nameof(fillRule));
        var optionalBounds = Bounds;
        if (!optionalBounds.HasValue) return false;
        var bounds = optionalBounds.Value;
        if (point.X < bounds.Left || point.X > bounds.Right ||
            point.Y < bounds.Top || point.Y > bounds.Bottom)
            return false;

        return DrawingPathHitTest.FillContains(geometry.Figures, point, fillRule, FlatteningTolerance);
    }

    public bool StrokeContains(Point point, DrawingStrokeStyle style)
    {
        if (style is null) throw new ArgumentNullException(nameof(style));
        ValidatePoint(point);
        if (style.Join == DrawingLineJoin.Miter || (style.DashPattern.Count > 0 && style.Cap != DrawingLineCap.Flat))
        {
            lock (geometry)
            {
                if (!ReferenceEquals(outlineStyle, style))
                {
                    var builder = new DrawingPathBuilder();
                    foreach (var figure in geometry.Figures)
                    {
                        if (figure.Points.Count == 0) continue;
                        builder.MoveTo(figure.Points[0].X, figure.Points[0].Y);
                        for (var i = 1; i < figure.Points.Count; i++) builder.LineTo(figure.Points[i].X, figure.Points[i].Y);
                        if (figure.Closed) builder.Close();
                    }
                    var next = builder.Build().StrokeToFillPath(style, FlatteningTolerance)
                        .CreateGeometrySnapshot(FlatteningTolerance);
                    outline = next;
                    outlineStyle = style;
                }
                return outline!.FillContains(point);
            }
        }
        var optionalBounds = Bounds;
        if (!optionalBounds.HasValue) return false;
        var bounds = optionalBounds.Value;
        var radius = style.Width / 2 * (style.Cap == DrawingLineCap.Square ? Math.Sqrt(2) : 1);
        if (point.X < bounds.Left - radius || point.X > bounds.Right + radius ||
            point.Y < bounds.Top - radius || point.Y > bounds.Bottom + radius)
            return false;

        return DrawingPathHitTest.StrokeContains(geometry, point, style);
    }

    public DrawingPathSample GetPointAtDistance(double distance)
    {
        if (!IsFinite(distance) || distance < 0)
            throw new ArgumentOutOfRangeException(nameof(distance));
        return DrawingPathHitTest.GetPointAtDistance(geometry, distance);
    }

    private static void ValidatePoint(Point point)
    {
        if (!IsFinite(point.X) || !IsFinite(point.Y))
            throw new ArgumentOutOfRangeException(nameof(point));
    }

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
