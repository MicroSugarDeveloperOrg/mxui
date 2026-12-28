namespace MicroSugar.Mxui.Rendering;

public enum DrawingPathBooleanOperation { Union, Intersect, Difference, Xor }

/// <summary>A position and unit tangent sampled from a flattened path.</summary>
public readonly struct DrawingPathSample
{
    internal DrawingPathSample(Point position, Point tangent, double distance, int figureIndex)
    {
        Position = position;
        Tangent = tangent;
        Distance = distance;
        FigureIndex = figureIndex;
    }

    public Point Position { get; }
    /// <summary>Unit direction stored as X/Y components in a <see cref="Point"/> value.</summary>
    public Point Tangent { get; }
    /// <summary>Cumulative drawable distance from the beginning of the path.</summary>
    public double Distance { get; }
    /// <summary>Zero-based figure index, including figures that contain no drawable segment.</summary>
    public int FigureIndex { get; }
}

/// <summary>Immutable managed path snapshot. Contains no platform resources; safe to reuse across frames.</summary>
public sealed class DrawingPath : IDrawingPath
{
    /// <summary>Reuse a managed snapshot, or validate and copy an external path contract.</summary>
    public static DrawingPath FromPath(IDrawingPath path)
    {
        if (path == null) throw new ArgumentNullException(nameof(path));
        if (path is DrawingPath snapshot) return snapshot;
        var commands = path.Commands ?? throw new ArgumentException("Path commands are required.", nameof(path));
        var builder = new DrawingPathBuilder();
        foreach (var command in commands)
        {
            switch (command.Kind)
            {
                case DrawingPathCommandKind.MoveTo: builder.MoveTo(command.P1.X, command.P1.Y); break;
                case DrawingPathCommandKind.LineTo: builder.LineTo(command.P1.X, command.P1.Y); break;
                case DrawingPathCommandKind.CubicTo: builder.CubicTo(command.P1.X, command.P1.Y, command.P2.X, command.P2.Y, command.P3.X, command.P3.Y); break;
                case DrawingPathCommandKind.Close: builder.Close(); break;
                default: throw new ArgumentException("Unknown path command.", nameof(path));
            }
        }
        return builder.Build();
    }

    public const double DefaultFlatteningTolerance = 0.25;
    public const int DefaultGeometryMaximumSegments = 65536;
    public const int DefaultBooleanMaximumSegments = 2048;
    public const int DefaultBooleanMaximumIntersections = 100000;
    public const int DefaultStrokeMaximumCenterlineSegments = 2048;
    public const int DefaultStrokeMaximumPrimitiveSegments = 8192;
    public const int DefaultStrokeMaximumIntersections = 100000;

    public IReadOnlyList<DrawingPathCommand> Commands { get; }

    /// <summary>
    /// Exact axis-aligned bounds of the path in its own logical coordinate space, or <c>null</c>
    /// when the path has no commands. Cubic extrema inside a segment are included; the control
    /// points themselves do not enlarge the result unless the curve reaches them.
    /// </summary>
    public Rect? Bounds { get; }

    internal DrawingPath(DrawingPathCommand[] commands)
    {
        Commands = Array.AsReadOnly(commands);
        Bounds = DrawingPathBounds.Calculate(commands);
    }

    /// <summary>
    /// Tests whether <paramref name="point"/> belongs to this path's filled area. Open figures are
    /// implicitly closed. Points on the boundary are included; figures without an enclosed area
    /// do not contribute a boundary or a fill. Cubic curves are adaptively flattened in logical
    /// coordinates using <paramref name="flatteningTolerance"/>.
    /// </summary>
    public bool FillContains(Point point, DrawingFillRule fillRule = DrawingFillRule.NonZero,
        double flatteningTolerance = DefaultFlatteningTolerance)
    {
        if (fillRule != DrawingFillRule.NonZero && fillRule != DrawingFillRule.EvenOdd)
            throw new ArgumentOutOfRangeException(nameof(fillRule));
        if (!IsFinite(point.X) || !IsFinite(point.Y))
            throw new ArgumentOutOfRangeException(nameof(point));
        if (!IsFinite(flatteningTolerance) || flatteningTolerance <= 0)
            throw new ArgumentOutOfRangeException(nameof(flatteningTolerance));
        if (Bounds is not Rect bounds || point.X < bounds.Left || point.X > bounds.Right ||
            point.Y < bounds.Top || point.Y > bounds.Bottom)
            return false;

        return DrawingPathHitTest.FillContains(Commands, point, fillRule, flatteningTolerance);
    }

    /// <summary>
    /// Tests whether <paramref name="point"/> belongs to the centered stroke described by
    /// <paramref name="style"/>. Only explicitly closed figures receive a closing stroke edge.
    /// Cubic curves are adaptively flattened in logical coordinates.
    /// </summary>
    public bool StrokeContains(Point point, DrawingStrokeStyle style,
        double flatteningTolerance = DefaultFlatteningTolerance)
    {
        if (style is null) throw new ArgumentNullException(nameof(style));
        if (!IsFinite(point.X) || !IsFinite(point.Y))
            throw new ArgumentOutOfRangeException(nameof(point));
        if (!IsFinite(flatteningTolerance) || flatteningTolerance <= 0)
            throw new ArgumentOutOfRangeException(nameof(flatteningTolerance));
        if (style.Join == DrawingLineJoin.Miter || (style.DashPattern.Count > 0 && style.Cap != DrawingLineCap.Flat))
            return StrokeToFillPath(style, flatteningTolerance).FillContains(point, DrawingFillRule.NonZero, flatteningTolerance);
        if (Bounds is not Rect bounds) return false;
        var radius = style.Width / 2 * (style.Cap == DrawingLineCap.Square ? Math.Sqrt(2) : 1);
        if (point.X < bounds.Left - radius || point.X > bounds.Right + radius ||
            point.Y < bounds.Top - radius || point.Y > bounds.Bottom + radius)
            return false;

        return DrawingPathHitTest.StrokeContains(Commands, point, style, flatteningTolerance);
    }

    /// <summary>
    /// Returns the length of all drawable segments. MoveTo jumps and implicit fill closure are not
    /// measured; an explicit Close contributes its closing edge. Cubic length is approximated with
    /// <paramref name="flatteningTolerance"/> in logical coordinates.
    /// </summary>
    public double GetLength(double flatteningTolerance = DefaultFlatteningTolerance)
    {
        ValidateFlatteningTolerance(flatteningTolerance);
        return DrawingPathHitTest.GetLength(Commands, flatteningTolerance);
    }

    /// <summary>
    /// Samples a position and unit tangent at a cumulative drawable distance. At a segment or
    /// figure boundary the incoming segment is selected, except distance zero selects the first
    /// drawable segment's outgoing tangent.
    /// </summary>
    public DrawingPathSample GetPointAtDistance(double distance,
        double flatteningTolerance = DefaultFlatteningTolerance)
    {
        if (!IsFinite(distance) || distance < 0)
            throw new ArgumentOutOfRangeException(nameof(distance));
        ValidateFlatteningTolerance(flatteningTolerance);
        return DrawingPathHitTest.GetPointAtDistance(Commands, distance, flatteningTolerance);
    }

    /// <summary>
    /// Flattens this path once and returns an immutable managed geometry snapshot for repeated
    /// hit testing, length queries, and distance sampling. The snapshot owns no platform resource.
    /// </summary>
    public DrawingPathGeometrySnapshot CreateGeometrySnapshot(
        double flatteningTolerance = DefaultFlatteningTolerance,
        int maximumSegments = DefaultGeometryMaximumSegments)
    {
        ValidateFlatteningTolerance(flatteningTolerance);
        if (maximumSegments <= 0) throw new ArgumentOutOfRangeException(nameof(maximumSegments));
        return new DrawingPathGeometrySnapshot(this, flatteningTolerance, maximumSegments);
    }

    /// <summary>
    /// Returns an independent path whose cubic segments are replaced by deterministic line
    /// segments. Figure order, open/closed state, and zero-length line commands are preserved.
    /// </summary>
    public DrawingPath Flatten(double flatteningTolerance = DefaultFlatteningTolerance,
        int maximumSegments = DefaultGeometryMaximumSegments)
    {
        ValidateFlatteningTolerance(flatteningTolerance);
        if (maximumSegments <= 0) throw new ArgumentOutOfRangeException(nameof(maximumSegments));

        var figures = DrawingPathHitTest.Flatten(Commands, flatteningTolerance, maximumSegments);
        var builder = new DrawingPathBuilder();
        for (var figureIndex = 0; figureIndex < figures.Count; figureIndex++)
        {
            var figure = figures[figureIndex];
            builder.MoveTo(figure.Points[0].X, figure.Points[0].Y);
            for (var pointIndex = 1; pointIndex < figure.Points.Count; pointIndex++)
                builder.LineTo(figure.Points[pointIndex].X, figure.Points[pointIndex].Y);
            if (figure.Closed) builder.Close();
        }
        return builder.Build();
    }

    /// <summary>
    /// Simplifies a line-only path by removing redundant intermediate points within a topology
    /// tolerance. Cubic paths must first be converted with <see cref="Flatten(double, int)"/>.
    /// </summary>
    public DrawingPath Simplify(double topologyTolerance = 1e-9,
        int maximumSegments = DefaultGeometryMaximumSegments) =>
        DrawingPathSimplifier.Simplify(this, topologyTolerance, maximumSegments);

    /// <summary>
    /// Creates an independent immutable path by applying <paramref name="transform"/> to every
    /// endpoint and cubic control point. Stroke widths are not embedded in path geometry.
    /// </summary>
    public DrawingPath Transform(DrawingTransform transform)
    {
        transform.Validate();
        var transformed = new DrawingPathCommand[Commands.Count];
        for (var i = 0; i < Commands.Count; i++)
        {
            var command = Commands[i];
            transformed[i] = command.Kind switch
            {
                DrawingPathCommandKind.MoveTo => new DrawingPathCommand(command.Kind,
                    TransformPathPoint(transform, command.P1)),
                DrawingPathCommandKind.LineTo => new DrawingPathCommand(command.Kind,
                    TransformPathPoint(transform, command.P1)),
                DrawingPathCommandKind.CubicTo => new DrawingPathCommand(command.Kind,
                    TransformPathPoint(transform, command.P1),
                    TransformPathPoint(transform, command.P2),
                    TransformPathPoint(transform, command.P3)),
                DrawingPathCommandKind.Close => new DrawingPathCommand(command.Kind),
                _ => throw new InvalidOperationException("Unknown path command kind.")
            };
        }
        return new DrawingPath(transformed);
    }

    /// <summary>Combines this path's filled area with another path and returns normalized line contours.</summary>
    public DrawingPath Combine(DrawingPath other, DrawingPathBooleanOperation operation,
        DrawingFillRule fillRule = DrawingFillRule.NonZero,
        DrawingFillRule otherFillRule = DrawingFillRule.NonZero,
        double flatteningTolerance = DefaultFlatteningTolerance,
        double topologyTolerance = 1e-9,
        int maximumSegments = DefaultBooleanMaximumSegments,
        int maximumIntersections = DefaultBooleanMaximumIntersections) =>
        DrawingPathBoolean.Combine(this, other, operation, fillRule, otherFillRule,
            flatteningTolerance, topologyTolerance, maximumSegments, maximumIntersections);

    /// <summary>
    /// Converts the centered stroke described by <paramref name="style"/> into normalized closed
    /// fill contours. Cubics and round geometry are approximated using
    /// <paramref name="flatteningTolerance"/>; <paramref name="topologyTolerance"/> controls only
    /// intersection snapping and contour normalization.
    /// </summary>
    /// <remarks>
    /// Open solid figures honor Flat, Round, or Square caps. Dashed runs use Flat caps, reset their
    /// phase for every figure, and retain joins only while a painted run crosses a vertex. The
    /// returned path owns managed commands only and may be filled with either NonZero or EvenOdd.
    /// This method performs topology normalization and allocates a new path; cache its result while
    /// the source path and style are unchanged instead of rebuilding it in every render frame.
    /// </remarks>
    /// <param name="style">The immutable stroke style to outline.</param>
    /// <param name="flatteningTolerance">The positive logical-pixel tolerance used to flatten curves and round geometry.</param>
    /// <param name="topologyTolerance">The positive logical-pixel tolerance used to snap intersections and normalize contours.</param>
    /// <param name="maximumCenterlineSegments">The positive maximum number of flattened centerline segments.</param>
    /// <param name="maximumPrimitiveSegments">The positive maximum number of outline primitive segments before normalization.</param>
    /// <param name="maximumIntersections">The positive maximum number of topology intersection events.</param>
    /// <returns>A new path containing only managed commands and no platform resources.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A tolerance is not finite and positive, or a complexity budget is not positive.</exception>
    /// <exception cref="InvalidOperationException">The input exceeds one of the requested complexity budgets.</exception>
    public DrawingPath StrokeToPath(DrawingStrokeStyle style,
        double flatteningTolerance = DefaultFlatteningTolerance,
        double topologyTolerance = 1e-9,
        int maximumCenterlineSegments = DefaultStrokeMaximumCenterlineSegments,
        int maximumPrimitiveSegments = DefaultStrokeMaximumPrimitiveSegments,
        int maximumIntersections = DefaultStrokeMaximumIntersections) =>
        DrawingPathStrokeOutline.Create(this, style, flatteningTolerance, topologyTolerance,
            maximumCenterlineSegments, maximumPrimitiveSegments, maximumIntersections);

    /// <summary>Build a rendering-only stroke mask without boolean contour normalization.
    /// Fill the whole returned path ONCE with NonZero: consistently oriented overlapping
    /// primitives represent their union without multiplying opacity. Do not fill figures
    /// individually or use EvenOdd. Use StrokeToPath when normalized boundary contours are required.</summary>
    public DrawingPath StrokeToFillPath(DrawingStrokeStyle style,
        double flatteningTolerance = DefaultFlatteningTolerance,
        int maximumCenterlineSegments = DefaultStrokeMaximumCenterlineSegments,
        int maximumPrimitiveSegments = DefaultStrokeMaximumPrimitiveSegments) =>
        DrawingPathStrokeOutline.CreatePrimitives(this, style, flatteningTolerance,
            maximumCenterlineSegments, maximumPrimitiveSegments);

    private static Point TransformPathPoint(DrawingTransform transform, Point point)
    {
        var transformed = transform.TransformPoint(point);
        if (!IsFinite(transformed.X) || !IsFinite(transformed.Y))
            throw new ArgumentOutOfRangeException(nameof(transform),
                "The transform produces a non-finite path coordinate.");
        return transformed;
    }

    private static void ValidateFlatteningTolerance(double flatteningTolerance)
    {
        if (!IsFinite(flatteningTolerance) || flatteningTolerance <= 0)
            throw new ArgumentOutOfRangeException(nameof(flatteningTolerance));
    }

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}

internal static class DrawingPathHitTest
{
    private const int MaximumSubdivisionDepth = 20;

    internal static bool FillContains(IReadOnlyList<DrawingPathCommand> commands, Point point,
        DrawingFillRule fillRule, double tolerance) =>
        FillContains(Flatten(commands, tolerance), point, fillRule, tolerance);

    internal static bool FillContains(IReadOnlyList<FlattenedFigure> figures, Point point,
        DrawingFillRule fillRule, double tolerance)
    {
        var winding = 0;
        var odd = false;
        var boundaryTolerance = Math.Max(1e-12, tolerance * 1e-9);

        for (var figureIndex = 0; figureIndex < figures.Count; figureIndex++)
        {
            var flattenedFigure = figures[figureIndex];
            var figure = flattenedFigure.Points;
            if (!HasArea(figure)) continue;

            for (var i = 0; i < figure.Count; i++)
            {
                var start = figure[i];
                var end = figure[(i + 1) % figure.Count];
                if (IsOnSegment(point, start, end, boundaryTolerance)) return true;

                var orientation = Orientation(start, end, point);
                if (start.Y <= point.Y)
                {
                    if (end.Y > point.Y && orientation > 0)
                    {
                        winding++;
                        odd = !odd;
                    }
                }
                else if (end.Y <= point.Y && orientation < 0)
                {
                    winding--;
                    odd = !odd;
                }
            }
        }

        return fillRule == DrawingFillRule.EvenOdd ? odd : winding != 0;
    }

    internal static bool StrokeContains(IReadOnlyList<DrawingPathCommand> commands, Point point,
        DrawingStrokeStyle style, double tolerance) =>
        StrokeContains(Flatten(commands, tolerance), point, style);

    internal static bool StrokeContains(IReadOnlyList<FlattenedFigure> figures, Point point,
        DrawingStrokeStyle style)
    {
        var radius = style.Width / 2;
        foreach (var figure in figures)
        {
            if (figure.Points.Count < 2) continue;
            var segmentCount = figure.Closed ? figure.Points.Count : figure.Points.Count - 1;
            var lengths = new double[segmentCount];
            var totalLength = 0d;
            for (var i = 0; i < segmentCount; i++)
            {
                var length = Distance(figure.Points[i], figure.Points[(i + 1) % figure.Points.Count]);
                lengths[i] = length;
                totalLength += length;
            }
            if (totalLength == 0) continue;

            var distance = 0d;
            for (var i = 0; i < segmentCount; i++)
            {
                var start = figure.Points[i];
                var end = figure.Points[(i + 1) % figure.Points.Count];
                var length = lengths[i];
                if (length > 0 && SegmentStrokeContains(point, start, end, distance, length, radius, style))
                    return true;
                distance += length;
            }

            if (style.DashPattern.Count == 0)
            {
                if (!figure.Closed && EndCapsContain(point, figure.Points, radius, style.Cap)) return true;
                if (JoinsContain(point, figure, lengths, radius, style.Join, null, totalLength)) return true;
            }
            else if (JoinsContain(point, figure, lengths, radius, style.Join, style, totalLength))
                return true;
        }
        return false;
    }

    internal static bool StrokeContains(FlattenedPathData geometry, Point point,
        DrawingStrokeStyle style)
    {
        var radius = style.Width / 2;
        for (var figureIndex = 0; figureIndex < geometry.FigureData.Count; figureIndex++)
        {
            var data = geometry.FigureData[figureIndex];
            var figure = data.Figure;
            if (data.TotalLength == 0) continue;

            var distance = 0d;
            for (var i = 0; i < data.SegmentLengths.Count; i++)
            {
                var start = figure.Points[i];
                var end = figure.Points[(i + 1) % figure.Points.Count];
                var length = data.SegmentLengths[i];
                if (length > 0 && SegmentStrokeContains(point, start, end, distance, length, radius, style))
                    return true;
                distance += length;
            }

            if (style.DashPattern.Count == 0)
            {
                if (!figure.Closed && EndCapsContain(point, figure.Points, radius, style.Cap)) return true;
                if (JoinsContain(point, figure, data.SegmentLengths, radius, style.Join,
                    null, data.TotalLength)) return true;
            }
            else if (JoinsContain(point, figure, data.SegmentLengths, radius, style.Join,
                style, data.TotalLength))
                return true;
        }
        return false;
    }

    internal static double GetLength(IReadOnlyList<DrawingPathCommand> commands, double tolerance)
        => GetLength(Flatten(commands, tolerance));

    internal static double GetLength(IReadOnlyList<FlattenedFigure> figures)
    {
        var total = 0d;
        for (var figureIndex = 0; figureIndex < figures.Count; figureIndex++)
        {
            var figure = figures[figureIndex];
            var segmentCount = figure.Closed ? figure.Points.Count : figure.Points.Count - 1;
            for (var i = 0; i < segmentCount; i++)
            {
                total += Distance(figure.Points[i], figure.Points[(i + 1) % figure.Points.Count]);
                if (double.IsInfinity(total))
                    throw new OverflowException("The flattened path length exceeds Double.MaxValue.");
            }
        }
        return total;
    }

    internal static DrawingPathSample GetPointAtDistance(IReadOnlyList<DrawingPathCommand> commands,
        double requestedDistance, double tolerance) =>
        GetPointAtDistance(Flatten(commands, tolerance), requestedDistance);

    internal static DrawingPathSample GetPointAtDistance(IReadOnlyList<FlattenedFigure> figures,
        double requestedDistance)
    {
        var remaining = requestedDistance;
        var cumulative = 0d;
        var hasDrawableSegment = false;

        for (var figureIndex = 0; figureIndex < figures.Count; figureIndex++)
        {
            var figure = figures[figureIndex];
            var segmentCount = figure.Closed ? figure.Points.Count : figure.Points.Count - 1;
            for (var i = 0; i < segmentCount; i++)
            {
                var start = figure.Points[i];
                var end = figure.Points[(i + 1) % figure.Points.Count];
                var length = Distance(start, end);
                if (length == 0) continue;
                if (double.IsInfinity(length) || double.IsInfinity(cumulative + length))
                    throw new OverflowException("The flattened path length exceeds Double.MaxValue.");
                hasDrawableSegment = true;

                if (remaining <= length)
                {
                    var amount = remaining / length;
                    var position = StableInterpolate(start, end, amount);
                    TryDirection(start, end, out var tangentX, out var tangentY);
                    return new DrawingPathSample(position, new Point(tangentX, tangentY),
                        cumulative + remaining, figureIndex);
                }

                remaining -= length;
                cumulative += length;
            }
        }

        if (!hasDrawableSegment)
            throw new InvalidOperationException("The path contains no drawable segment.");
        throw new ArgumentOutOfRangeException(nameof(requestedDistance),
            "Distance exceeds the flattened path length.");
    }

    internal static DrawingPathSample GetPointAtDistance(FlattenedPathData geometry,
        double requestedDistance)
    {
        if (geometry.Segments.Count == 0)
            throw new InvalidOperationException("The path contains no drawable segment.");
        if (requestedDistance > geometry.Length)
            throw new ArgumentOutOfRangeException(nameof(requestedDistance),
                "Distance exceeds the flattened path length.");

        var low = 0;
        var high = geometry.Segments.Count - 1;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (geometry.Segments[middle].EndDistance >= requestedDistance)
                high = middle;
            else
                low = middle + 1;
        }

        var segment = geometry.Segments[low];
        var amount = (requestedDistance - segment.StartDistance) / segment.Length;
        var position = StableInterpolate(segment.Start, segment.End, amount);
        TryDirection(segment.Start, segment.End, out var tangentX, out var tangentY);
        return new DrawingPathSample(position, new Point(tangentX, tangentY),
            requestedDistance, segment.FigureIndex);
    }

    internal static FlattenedPathData CreateGeometryData(IReadOnlyList<FlattenedFigure> figures)
    {
        var figureData = new FlattenedFigureData[figures.Count];
        var segments = new List<FlattenedSegmentData>();
        var totalLength = 0d;

        for (var figureIndex = 0; figureIndex < figures.Count; figureIndex++)
        {
            var figure = figures[figureIndex];
            var segmentCount = figure.Closed ? figure.Points.Count : figure.Points.Count - 1;
            var lengths = new double[segmentCount];
            var figureLength = 0d;
            for (var segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
            {
                var start = figure.Points[segmentIndex];
                var end = figure.Points[(segmentIndex + 1) % figure.Points.Count];
                var length = Distance(start, end);
                lengths[segmentIndex] = length;
                if (length == 0) continue;
                if (double.IsInfinity(totalLength + length))
                    throw new OverflowException("The flattened path length exceeds Double.MaxValue.");
                segments.Add(new FlattenedSegmentData(start, end, length, totalLength,
                    totalLength + length, figureIndex));
                totalLength += length;
                figureLength += length;
            }
            figureData[figureIndex] = new FlattenedFigureData(figure, lengths, figureLength);
        }

        return new FlattenedPathData(figures, figureData, segments.ToArray(), totalLength);
    }

    internal static List<FlattenedFigure> Flatten(IReadOnlyList<DrawingPathCommand> commands,
        double tolerance, int maximumSegments = int.MaxValue)
    {
        var figures = new List<FlattenedFigure>();
        FlattenedFigure? figure = null;
        var current = default(Point);
        var generatedSegments = 0;

        foreach (var command in commands)
        {
            switch (command.Kind)
            {
                case DrawingPathCommandKind.MoveTo:
                    if (figure is not null) figures.Add(figure);
                    figure = new FlattenedFigure(command.P1);
                    current = command.P1;
                    break;
                case DrawingPathCommandKind.LineTo:
                    EnsureSegmentBudget(++generatedSegments, maximumSegments);
                    figure!.Points.Add(command.P1);
                    current = command.P1;
                    break;
                case DrawingPathCommandKind.CubicTo:
                    FlattenCubic(figure!.Points, current, command.P1, command.P2, command.P3,
                        tolerance, ref generatedSegments, maximumSegments);
                    current = command.P3;
                    break;
                case DrawingPathCommandKind.Close:
                    EnsureSegmentBudget(++generatedSegments, maximumSegments);
                    figure!.Closed = true;
                    break;
            }
        }

        if (figure is not null) figures.Add(figure);
        return figures;
    }

    private static bool SegmentStrokeContains(Point point, Point start, Point end,
        double figureDistance, double length, double radius, DrawingStrokeStyle style)
    {
        if (!TryGetFlatSegmentProjection(point, start, end, radius, out var projection)) return false;
        return style.DashPattern.Count == 0 ||
            IsDashPaintedOrBoundary(style, figureDistance + projection * length);
    }

    private static bool EndCapsContain(Point point, IReadOnlyList<Point> points, double radius,
        DrawingLineCap cap)
    {
        if (cap == DrawingLineCap.Flat) return false;
        var firstSegment = FirstNonDegenerateSegment(points, true);
        var lastSegment = FirstNonDegenerateSegment(points, false);
        if (firstSegment is null || lastSegment is null) return false;
        if (cap == DrawingLineCap.Round)
            return CircleContains(point, points[0], radius) || CircleContains(point, points[points.Count - 1], radius);

        return SquareCapContains(point, points[0], firstSegment.Value.Start, firstSegment.Value.End,
                   radius, true) ||
            SquareCapContains(point, points[points.Count - 1], lastSegment.Value.Start,
                lastSegment.Value.End, radius, false);
    }

    private static bool JoinsContain(Point point, FlattenedFigure figure, IReadOnlyList<double> lengths,
        double radius, DrawingLineJoin join, DrawingStrokeStyle? dashStyle, double totalLength)
    {
        var firstVertex = figure.Closed ? 0 : 1;
        var lastVertex = figure.Closed ? figure.Points.Count - 1 : figure.Points.Count - 2;
        var vertexDistance = 0d;
        for (var vertex = 0; vertex < figure.Points.Count; vertex++)
        {
            if (vertex > 0) vertexDistance += lengths[vertex - 1];
            if (vertex < firstVertex || vertex > lastVertex ||
                (dashStyle is not null &&
                 !DashContinuesAcross(dashStyle, vertexDistance, totalLength, figure.Closed)))
                continue;

            var previous = (vertex - 1 + figure.Points.Count) % figure.Points.Count;
            var next = (vertex + 1) % figure.Points.Count;
            if (lengths[previous] == 0 || lengths[vertex % lengths.Count] == 0) continue;
            var center = figure.Points[vertex];
            if (join == DrawingLineJoin.Round)
            {
                if (CircleContains(point, center, radius)) return true;
            }
            else if (BevelJoinContains(point, figure.Points[previous], center,
                figure.Points[next], radius))
                return true;
        }
        return false;
    }

    private static bool DashContinuesAcross(DrawingStrokeStyle style, double distance,
        double totalLength, bool closed)
    {
        var minimum = double.MaxValue;
        for (var i = 0; i < style.DashPattern.Count; i++) minimum = Math.Min(minimum, style.DashPattern[i]);
        var epsilon = minimum * 1e-9;
        var before = distance - epsilon;
        var after = distance + epsilon;
        if (closed && distance == 0) before = totalLength - epsilon;
        return before >= 0 && after <= totalLength && IsDashPainted(style, before) && IsDashPainted(style, after);
    }

    private static bool IsDashPainted(DrawingStrokeStyle style, double distance)
    {
        GetDashState(style, distance, out var painted, out _);
        return painted;
    }

    private static bool IsDashPaintedOrBoundary(DrawingStrokeStyle style, double distance)
    {
        GetDashState(style, distance, out var painted, out _);
        if (painted) return true;

        var period = 0d;
        for (var i = 0; i < style.DashPattern.Count; i++) period += style.DashPattern[i];
        var position = (distance + style.DashOffset) % period;
        if (position < 0) position += period;
        var boundaryTolerance = Math.Max(1d, period) * 1e-12;
        var boundary = 0d;
        for (var i = 0; i < style.DashPattern.Count; i++)
        {
            if (Math.Abs(position - boundary) <= boundaryTolerance) return true;
            boundary += style.DashPattern[i];
        }
        return Math.Abs(position - period) <= boundaryTolerance;
    }

    private static void GetDashState(DrawingStrokeStyle style, double distance,
        out bool painted, out double remaining)
    {
        var period = 0d;
        for (var i = 0; i < style.DashPattern.Count; i++) period += style.DashPattern[i];
        var position = (distance + style.DashOffset) % period;
        if (position < 0) position += period;
        for (var i = 0; i < style.DashPattern.Count; i++)
        {
            var length = style.DashPattern[i];
            if (position < length)
            {
                painted = i % 2 == 0;
                remaining = length - position;
                return;
            }
            position -= length;
        }
        painted = true;
        remaining = style.DashPattern[0];
    }

    private static bool FlatSegmentContains(Point point, Point start, Point end, double radius)
        => TryGetFlatSegmentProjection(point, start, end, radius, out _);

    private static bool TryGetFlatSegmentProjection(Point point, Point start, Point end,
        double radius, out double projection)
    {
        var scale = Math.Max(1d, MaxAbs(point, start, end));
        var startX = start.X / scale;
        var startY = start.Y / scale;
        var dx = end.X / scale - startX;
        var dy = end.Y / scale - startY;
        var px = point.X / scale - startX;
        var py = point.Y / scale - startY;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared == 0)
        {
            projection = 0;
            return false;
        }
        projection = (px * dx + py * dy) / lengthSquared;
        if (projection < 0 || projection > 1) return false;
        var cross = dx * py - dy * px;
        return Math.Abs(cross) <= radius / scale * Math.Sqrt(lengthSquared) + 1e-14;
    }

    private static bool CircleContains(Point point, Point center, double radius)
    {
        var scale = Math.Max(1d, MaxAbs(point, center, center));
        var dx = point.X / scale - center.X / scale;
        var dy = point.Y / scale - center.Y / scale;
        var scaledRadius = radius / scale;
        return dx * dx + dy * dy <= scaledRadius * scaledRadius + 1e-14;
    }

    private static bool SquareCapContains(Point point, Point center, Point segmentStart,
        Point segmentEnd, double radius, bool startCap)
    {
        var dx = segmentEnd.X - segmentStart.X;
        var dy = segmentEnd.Y - segmentStart.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length == 0 || double.IsInfinity(length)) return false;
        var direction = startCap ? -1 : 1;
        var outside = new Point(center.X + direction * dx / length * radius,
            center.Y + direction * dy / length * radius);
        return startCap ? FlatSegmentContains(point, outside, center, radius) :
            FlatSegmentContains(point, center, outside, radius);
    }

    private static bool BevelJoinContains(Point point, Point previous, Point center, Point next,
        double radius)
    {
        if (!TryDirection(previous, center, out var incomingX, out var incomingY) ||
            !TryDirection(center, next, out var outgoingX, out var outgoingY)) return false;
        var cross = incomingX * outgoingY - incomingY * outgoingX;
        if (cross == 0) return false;
        var side = cross > 0 ? 1d : -1d;
        var first = new Point(center.X + side * incomingY * radius,
            center.Y - side * incomingX * radius);
        var second = new Point(center.X + side * outgoingY * radius,
            center.Y - side * outgoingX * radius);
        return TriangleContains(point, center, first, second);
    }

    private static bool TriangleContains(Point point, Point first, Point second, Point third)
    {
        var one = Orientation(first, second, point);
        var two = Orientation(second, third, point);
        var three = Orientation(third, first, point);
        var hasNegative = one < 0 || two < 0 || three < 0;
        var hasPositive = one > 0 || two > 0 || three > 0;
        return !(hasNegative && hasPositive);
    }

    private static bool TryDirection(Point start, Point end, out double x, out double y)
    {
        var scale = Math.Max(1d, MaxAbs(start, end, end));
        x = end.X / scale - start.X / scale;
        y = end.Y / scale - start.Y / scale;
        var length = Math.Sqrt(x * x + y * y);
        if (length == 0) return false;
        x /= length;
        y /= length;
        return true;
    }

    private static (Point Start, Point End)? FirstNonDegenerateSegment(IReadOnlyList<Point> points,
        bool fromStart)
    {
        if (fromStart)
        {
            for (var i = 0; i < points.Count - 1; i++)
                if (!points[i].Equals(points[i + 1])) return (points[i], points[i + 1]);
        }
        else
        {
            for (var i = points.Count - 1; i > 0; i--)
                if (!points[i - 1].Equals(points[i])) return (points[i - 1], points[i]);
        }
        return null;
    }

    private static double Distance(Point first, Point second)
    {
        var scale = Math.Max(1d, MaxAbs(first, second, second));
        var dx = first.X / scale - second.X / scale;
        var dy = first.Y / scale - second.Y / scale;
        return Math.Sqrt(dx * dx + dy * dy) * scale;
    }

    private static Point StableInterpolate(Point start, Point end, double amount)
    {
        if (amount <= 0) return start;
        if (amount >= 1) return end;
        var inverse = 1 - amount;
        return new Point(start.X * inverse + end.X * amount,
            start.Y * inverse + end.Y * amount);
    }

    private static void FlattenCubic(List<Point> points, Point start, Point control1, Point control2,
        Point end, double tolerance, ref int generatedSegments, int maximumSegments)
    {
        var pending = new Stack<CubicSegment>();
        pending.Push(new CubicSegment(start, control1, control2, end, 0));

        while (pending.Count > 0)
        {
            var segment = pending.Pop();
            if (segment.Depth >= MaximumSubdivisionDepth ||
                IsFlatEnough(segment.Start, segment.Control1, segment.Control2, segment.End, tolerance))
            {
                EnsureSegmentBudget(++generatedSegments, maximumSegments);
                points.Add(segment.End);
                continue;
            }

            var p01 = Midpoint(segment.Start, segment.Control1);
            var p12 = Midpoint(segment.Control1, segment.Control2);
            var p23 = Midpoint(segment.Control2, segment.End);
            var p012 = Midpoint(p01, p12);
            var p123 = Midpoint(p12, p23);
            var middle = Midpoint(p012, p123);
            var depth = segment.Depth + 1;

            pending.Push(new CubicSegment(middle, p123, p23, segment.End, depth));
            pending.Push(new CubicSegment(segment.Start, p01, p012, middle, depth));
        }
    }

    private static void EnsureSegmentBudget(int generatedSegments, int maximumSegments)
    {
        if (generatedSegments > maximumSegments)
            throw new InvalidOperationException(
                "Path flattening exceeded the segment budget. Increase maximumSegments or use a larger flatteningTolerance.");
    }

    private static bool IsFlatEnough(Point start, Point control1, Point control2, Point end,
        double tolerance)
    {
        // The second-difference test also detects a collinear curve that reverses direction.
        // A perpendicular-distance-only test would collapse such a curve to its endpoint chord
        // and change both its boundary and its winding contribution.
        var scale = Math.Max(1d, MaxAbs(start, control1, control2, end));
        var toleranceAtScale = Math.Max(tolerance / scale, 1e-14);
        var startX = start.X / scale;
        var startY = start.Y / scale;
        var control1X = control1.X / scale;
        var control1Y = control1.Y / scale;
        var control2X = control2.X / scale;
        var control2Y = control2.Y / scale;
        var endX = end.X / scale;
        var endY = end.Y / scale;
        var ux = 3 * control1X - 2 * startX - endX;
        var uy = 3 * control1Y - 2 * startY - endY;
        var vx = 3 * control2X - 2 * endX - startX;
        var vy = 3 * control2Y - 2 * endY - startY;
        var error = Math.Max(ux * ux, vx * vx) + Math.Max(uy * uy, vy * vy);
        return error <= 16 * toleranceAtScale * toleranceAtScale;
    }

    private static double DistanceToLine(Point point, Point start, Point end)
    {
        var scale = Math.Max(1d, MaxAbs(point, start, end));
        var px = point.X / scale;
        var py = point.Y / scale;
        var sx = start.X / scale;
        var sy = start.Y / scale;
        var dx = end.X / scale - sx;
        var dy = end.Y / scale - sy;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length == 0) return Math.Sqrt(Square(px - sx) + Square(py - sy)) * scale;
        return Math.Abs(dx * (sy - py) - (sx - px) * dy) / length * scale;
    }

    private static bool HasArea(IReadOnlyList<Point> points)
    {
        if (points.Count < 3) return false;
        var first = points[0];
        var secondIndex = 1;
        while (secondIndex < points.Count && points[secondIndex].Equals(first)) secondIndex++;
        if (secondIndex == points.Count) return false;
        var second = points[secondIndex];
        for (var i = secondIndex + 1; i < points.Count; i++)
        {
            if (Orientation(first, second, points[i]) != 0) return true;
        }
        return false;
    }

    private static bool IsOnSegment(Point point, Point start, Point end, double tolerance)
    {
        if (point.X < Math.Min(start.X, end.X) - tolerance ||
            point.X > Math.Max(start.X, end.X) + tolerance ||
            point.Y < Math.Min(start.Y, end.Y) - tolerance ||
            point.Y > Math.Max(start.Y, end.Y) + tolerance)
            return false;

        return DistanceToLine(point, start, end) <= tolerance;
    }

    private static double Orientation(Point start, Point end, Point point)
    {
        var scale = Math.Max(1d, MaxAbs(start, end, point));
        var startX = start.X / scale;
        var startY = start.Y / scale;
        return (end.X / scale - startX) * (point.Y / scale - startY) -
            (end.Y / scale - startY) * (point.X / scale - startX);
    }

    private static double MaxAbs(Point first, Point second, Point third) => Math.Max(
        Math.Max(Math.Abs(first.X), Math.Abs(first.Y)),
        Math.Max(Math.Max(Math.Abs(second.X), Math.Abs(second.Y)),
            Math.Max(Math.Abs(third.X), Math.Abs(third.Y))));

    private static double MaxAbs(Point first, Point second, Point third, Point fourth) =>
        Math.Max(MaxAbs(first, second, third), Math.Max(Math.Abs(fourth.X), Math.Abs(fourth.Y)));

    private static Point Midpoint(Point first, Point second) =>
        new(first.X / 2 + second.X / 2, first.Y / 2 + second.Y / 2);

    private static double Square(double value) => value * value;

    internal sealed class FlattenedFigure
    {
        internal FlattenedFigure(Point start) => Points = new List<Point> { start };
        internal List<Point> Points { get; }
        internal bool Closed { get; set; }
    }

    internal sealed class FlattenedPathData
    {
        internal FlattenedPathData(IReadOnlyList<FlattenedFigure> figures,
            IReadOnlyList<FlattenedFigureData> figureData,
            IReadOnlyList<FlattenedSegmentData> segments, double length)
        {
            Figures = figures;
            FigureData = figureData;
            Segments = segments;
            Length = length;
        }

        internal IReadOnlyList<FlattenedFigure> Figures { get; }
        internal IReadOnlyList<FlattenedFigureData> FigureData { get; }
        internal IReadOnlyList<FlattenedSegmentData> Segments { get; }
        internal double Length { get; }
    }

    internal readonly struct FlattenedFigureData
    {
        internal FlattenedFigureData(FlattenedFigure figure,
            IReadOnlyList<double> segmentLengths, double totalLength)
        {
            Figure = figure;
            SegmentLengths = segmentLengths;
            TotalLength = totalLength;
        }

        internal FlattenedFigure Figure { get; }
        internal IReadOnlyList<double> SegmentLengths { get; }
        internal double TotalLength { get; }
    }

    internal readonly struct FlattenedSegmentData
    {
        internal FlattenedSegmentData(Point start, Point end, double length,
            double startDistance, double endDistance, int figureIndex)
        {
            Start = start;
            End = end;
            Length = length;
            StartDistance = startDistance;
            EndDistance = endDistance;
            FigureIndex = figureIndex;
        }

        internal Point Start { get; }
        internal Point End { get; }
        internal double Length { get; }
        internal double StartDistance { get; }
        internal double EndDistance { get; }
        internal int FigureIndex { get; }
    }

    private readonly struct CubicSegment
    {
        internal CubicSegment(Point start, Point control1, Point control2, Point end, int depth)
        {
            Start = start;
            Control1 = control1;
            Control2 = control2;
            End = end;
            Depth = depth;
        }

        internal Point Start { get; }
        internal Point Control1 { get; }
        internal Point Control2 { get; }
        internal Point End { get; }
        internal int Depth { get; }
    }
}

internal static class DrawingPathBounds
{
    internal static Rect? Calculate(IReadOnlyList<DrawingPathCommand> commands)
    {
        if (commands.Count == 0) return null;

        var hasPoint = false;
        var current = default(Point);
        var figureStart = default(Point);
        var minX = 0d;
        var minY = 0d;
        var maxX = 0d;
        var maxY = 0d;

        void Include(Point point)
        {
            if (!hasPoint)
            {
                minX = maxX = point.X;
                minY = maxY = point.Y;
                hasPoint = true;
                return;
            }

            minX = Math.Min(minX, point.X);
            minY = Math.Min(minY, point.Y);
            maxX = Math.Max(maxX, point.X);
            maxY = Math.Max(maxY, point.Y);
        }

        foreach (var command in commands)
        {
            switch (command.Kind)
            {
                case DrawingPathCommandKind.MoveTo:
                    current = figureStart = command.P1;
                    Include(current);
                    break;
                case DrawingPathCommandKind.LineTo:
                    Include(command.P1);
                    current = command.P1;
                    break;
                case DrawingPathCommandKind.CubicTo:
                    IncludeCubic(current, command.P1, command.P2, command.P3, Include);
                    current = command.P3;
                    break;
                case DrawingPathCommandKind.Close:
                    Include(figureStart);
                    current = figureStart;
                    break;
            }
        }

        return hasPoint ? new Rect(minX, minY, maxX - minX, maxY - minY) : null;
    }

    private static void IncludeCubic(Point start, Point control1, Point control2, Point end,
        Action<Point> include)
    {
        include(start);
        include(end);

        IncludeAxisExtrema(start.X, control1.X, control2.X, end.X,
            (t, value) => include(new Point(value, Evaluate(start.Y, control1.Y, control2.Y, end.Y, t))));
        IncludeAxisExtrema(start.Y, control1.Y, control2.Y, end.Y,
            (t, value) => include(new Point(Evaluate(start.X, control1.X, control2.X, end.X, t), value)));
    }

    private static void IncludeAxisExtrema(double start, double control1, double control2, double end,
        Action<double, double> include)
    {
        var scale = Math.Max(Math.Max(Math.Abs(start), Math.Abs(control1)),
            Math.Max(Math.Abs(control2), Math.Abs(end)));
        if (scale == 0) return;
        start /= scale;
        control1 /= scale;
        control2 /= scale;
        end /= scale;

        // B'(t) / 3 = a*t^2 + b*t + c.
        var a = -start + 3 * control1 - 3 * control2 + end;
        var b = 2 * (start - 2 * control1 + control2);
        var c = control1 - start;

        if (Math.Abs(a) < 1e-14)
        {
            if (Math.Abs(b) < 1e-14) return;
            IncludeAt(-c / b);
            return;
        }

        var discriminant = b * b - 4 * a * c;
        if (discriminant < 0) return;
        var root = Math.Sqrt(discriminant);
        IncludeAt((-b + root) / (2 * a));
        if (root > 0) IncludeAt((-b - root) / (2 * a));

        void IncludeAt(double t)
        {
            if (t > 0 && t < 1) include(t, Evaluate(start, control1, control2, end, t) * scale);
        }
    }

    private static double Evaluate(double start, double control1, double control2, double end, double t)
    {
        var inverse = 1 - t;
        var first = inverse * start + t * control1;
        var second = inverse * control1 + t * control2;
        var third = inverse * control2 + t * end;
        var left = inverse * first + t * second;
        var right = inverse * second + t * third;
        return inverse * left + t * right;
    }

}

/// <summary>Mutable, single-threaded builder. Line/curve/Close require a preceding MoveTo.
/// After Close, start a new figure with MoveTo. Build copies commands and does not reset the builder.</summary>
public sealed class DrawingPathBuilder
{
    private readonly List<DrawingPathCommand> _commands = new();
    private bool _open;
    public DrawingPathBuilder MoveTo(double x, double y)
    {
        _commands.Add(new(DrawingPathCommandKind.MoveTo, Point(x, y)));
        _open = true;
        return this;
    }
    public DrawingPathBuilder LineTo(double x, double y)
    {
        RequireFigure();
        _commands.Add(new(DrawingPathCommandKind.LineTo, Point(x, y)));
        return this;
    }
    /// <summary>Adds a quadratic Bézier segment and stores its exact cubic Bézier equivalent.</summary>
    /// <param name="controlX">The finite X coordinate of the quadratic control point.</param>
    /// <param name="controlY">The finite Y coordinate of the quadratic control point.</param>
    /// <param name="x">The finite X coordinate of the end point.</param>
    /// <param name="y">The finite Y coordinate of the end point.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="InvalidOperationException">No figure is open.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not finite or the converted cubic is not representable.</exception>
    public DrawingPathBuilder QuadraticTo(double controlX, double controlY, double x, double y)
    {
        RequireFigure();
        var control = Point(controlX, controlY);
        var end = Point(x, y);
        var start = CurrentPoint();
        var control1 = Point(QuadraticControl(start.X, control.X),
            QuadraticControl(start.Y, control.Y));
        var control2 = Point(QuadraticControl(end.X, control.X),
            QuadraticControl(end.Y, control.Y));
        _commands.Add(new(DrawingPathCommandKind.CubicTo, control1, control2, end));
        return this;
    }
    /// <summary>Adds a circular arc using radians. Positive sweeps run clockwise in Y-down space.</summary>
    /// <param name="centerX">The finite X coordinate of the circle center.</param>
    /// <param name="centerY">The finite Y coordinate of the circle center.</param>
    /// <param name="radius">The finite, positive circle radius.</param>
    /// <param name="startAngle">The finite start angle in radians.</param>
    /// <param name="sweepAngle">The finite sweep in radians, in the inclusive range [-2π, 2π].</param>
    /// <returns>This builder. A zero sweep leaves it unchanged.</returns>
    /// <exception cref="InvalidOperationException">No figure is open.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A value is outside its documented range or generated geometry is not finite.</exception>
    public DrawingPathBuilder ArcTo(double centerX, double centerY, double radius,
        double startAngle, double sweepAngle)
    {
        RequireFigure();
        if (!Finite(radius) || radius <= 0) throw new ArgumentOutOfRangeException(nameof(radius));
        return EllipticalArcTo(centerX, centerY, radius, radius, 0, startAngle, sweepAngle);
    }

    /// <summary>
    /// Adds a rotated elliptical arc using center parameters and stores up to four cubic segments.
    /// A line connects the current point to the arc start when they differ.
    /// </summary>
    /// <param name="centerX">The finite X coordinate of the ellipse center.</param>
    /// <param name="centerY">The finite Y coordinate of the ellipse center.</param>
    /// <param name="radiusX">The finite, positive horizontal radius before rotation.</param>
    /// <param name="radiusY">The finite, positive vertical radius before rotation.</param>
    /// <param name="rotation">The finite clockwise ellipse rotation in radians.</param>
    /// <param name="startAngle">The finite start angle in radians before rotation.</param>
    /// <param name="sweepAngle">The finite sweep in radians, in the inclusive range [-2π, 2π].</param>
    /// <returns>This builder. A zero sweep leaves it unchanged.</returns>
    /// <exception cref="InvalidOperationException">No figure is open.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A value is outside its documented range or generated geometry is not finite.</exception>
    public DrawingPathBuilder EllipticalArcTo(double centerX, double centerY,
        double radiusX, double radiusY, double rotation, double startAngle, double sweepAngle)
    {
        RequireFigure();
        var center = Point(centerX, centerY);
        if (!Finite(radiusX) || radiusX <= 0) throw new ArgumentOutOfRangeException(nameof(radiusX));
        if (!Finite(radiusY) || radiusY <= 0) throw new ArgumentOutOfRangeException(nameof(radiusY));
        if (!Finite(rotation)) throw new ArgumentOutOfRangeException(nameof(rotation));
        if (!Finite(startAngle)) throw new ArgumentOutOfRangeException(nameof(startAngle));
        if (!Finite(sweepAngle) || Math.Abs(sweepAngle) > Math.PI * 2)
            throw new ArgumentOutOfRangeException(nameof(sweepAngle));
        if (sweepAngle == 0) return this;

        var normalizedRotation = rotation % (Math.PI * 2);
        var normalizedStart = startAngle % (Math.PI * 2);
        var cosineRotation = SnapUnit(Math.Cos(normalizedRotation));
        var sineRotation = SnapUnit(Math.Sin(normalizedRotation));
        var start = EllipsePoint(center, radiusX, radiusY, cosineRotation, sineRotation,
            normalizedStart);
        var generated = new List<DrawingPathCommand>(5);
        if (!CurrentPoint().Equals(start))
            generated.Add(new DrawingPathCommand(DrawingPathCommandKind.LineTo, start));

        var segmentCount = (int)Math.Ceiling(Math.Abs(sweepAngle) / (Math.PI / 2));
        var segmentSweep = sweepAngle / segmentCount;
        var current = start;
        var fullCircle = Math.Abs(sweepAngle) == Math.PI * 2;
        for (var i = 0; i < segmentCount; i++)
        {
            var angle = normalizedStart + segmentSweep * i;
            var endAngle = angle + segmentSweep;
            var end = fullCircle && i == segmentCount - 1
                ? start
                : EllipsePoint(center, radiusX, radiusY, cosineRotation, sineRotation, endAngle);
            var tangentStart = EllipseTangent(radiusX, radiusY, cosineRotation,
                sineRotation, angle);
            var tangentEnd = EllipseTangent(radiusX, radiusY, cosineRotation,
                sineRotation, endAngle);
            var factor = 4d / 3d * Math.Tan(segmentSweep / 4d);
            var control1 = Point(current.X + factor * tangentStart.X,
                current.Y + factor * tangentStart.Y);
            var control2 = Point(end.X - factor * tangentEnd.X,
                end.Y - factor * tangentEnd.Y);
            generated.Add(new DrawingPathCommand(DrawingPathCommandKind.CubicTo,
                control1, control2, end));
            current = end;
        }

        _commands.AddRange(generated);
        return this;
    }
    /// <summary>Adds a new closed rectangular figure and ends any previously open figure.</summary>
    /// <param name="bounds">Finite bounds with positive width and height.</param>
    /// <returns>This builder, positioned after the new closed figure.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> is not finite and positive.</exception>
    public DrawingPathBuilder AddRectangle(Rect bounds)
    {
        ValidateShapeBounds(bounds);
        var shape = new DrawingPathBuilder()
            .MoveTo(bounds.Left, bounds.Top)
            .LineTo(bounds.Right, bounds.Top)
            .LineTo(bounds.Right, bounds.Bottom)
            .LineTo(bounds.Left, bounds.Bottom)
            .Close();
        return AppendShape(shape);
    }
    /// <summary>Adds a new closed ellipse bounded by <paramref name="bounds"/> and ends any previously open figure.</summary>
    /// <param name="bounds">Finite bounds with positive width and height.</param>
    /// <returns>This builder, positioned after the new closed figure.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> is not finite and positive.</exception>
    public DrawingPathBuilder AddEllipse(Rect bounds)
    {
        ValidateShapeBounds(bounds);
        var radiusX = bounds.Width / 2;
        var radiusY = bounds.Height / 2;
        var centerX = bounds.Left + radiusX;
        var centerY = bounds.Top + radiusY;
        var shape = new DrawingPathBuilder()
            .MoveTo(bounds.Right, centerY)
            .EllipticalArcTo(centerX, centerY, radiusX, radiusY, 0, 0, Math.PI * 2)
            .Close();
        return AppendShape(shape);
    }
    /// <summary>Adds a new closed rounded rectangle with one circular radius for all corners.</summary>
    /// <param name="bounds">Finite bounds with positive width and height.</param>
    /// <param name="radius">A finite radius. Negative values become zero and oversized values are scaled to fit.</param>
    /// <returns>This builder, positioned after the new closed figure.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> is invalid or <paramref name="radius"/> is not finite.</exception>
    public DrawingPathBuilder AddRoundedRectangle(Rect bounds, double radius)
    {
        if (!Finite(radius)) throw new ArgumentOutOfRangeException(nameof(radius));
        return AddRoundedRectangle(bounds, new CornerRadius(radius));
    }

    /// <summary>
    /// Adds a new closed rounded rectangle. Negative radii become zero and oversized corner pairs
    /// are uniformly scaled to fit the rectangle.
    /// </summary>
    /// <param name="bounds">Finite bounds with positive width and height.</param>
    /// <param name="cornerRadius">Finite radii in top-left, top-right, bottom-right, bottom-left order.</param>
    /// <returns>This builder, positioned after the new closed figure.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> is invalid or a corner radius is not finite.</exception>
    public DrawingPathBuilder AddRoundedRectangle(Rect bounds, CornerRadius cornerRadius)
    {
        ValidateShapeBounds(bounds);
        ValidateCornerRadii(cornerRadius);
        if (cornerRadius.IsElliptical) return AddEllipticalRoundedRectangle(bounds, cornerRadius);
        var topLeft = Math.Max(0, cornerRadius.TopLeft);
        var topRight = Math.Max(0, cornerRadius.TopRight);
        var bottomRight = Math.Max(0, cornerRadius.BottomRight);
        var bottomLeft = Math.Max(0, cornerRadius.BottomLeft);
        var scale = Math.Min(Math.Min(CornerScale(bounds.Width, topLeft, topRight),
                CornerScale(bounds.Width, bottomLeft, bottomRight)),
            Math.Min(CornerScale(bounds.Height, topLeft, bottomLeft),
                CornerScale(bounds.Height, topRight, bottomRight)));
        topLeft *= scale;
        topRight *= scale;
        bottomRight *= scale;
        bottomLeft *= scale;

        if (topLeft == 0 && topRight == 0 && bottomRight == 0 && bottomLeft == 0)
            return AddRectangle(bounds);

        var shape = new DrawingPathBuilder().MoveTo(bounds.Left + topLeft, bounds.Top);
        shape.LineTo(bounds.Right - topRight, bounds.Top);
        if (topRight > 0)
            shape.ArcTo(bounds.Right - topRight, bounds.Top + topRight, topRight,
                -Math.PI / 2, Math.PI / 2);
        shape.LineTo(bounds.Right, bounds.Bottom - bottomRight);
        if (bottomRight > 0)
            shape.ArcTo(bounds.Right - bottomRight, bounds.Bottom - bottomRight, bottomRight,
                0, Math.PI / 2);
        shape.LineTo(bounds.Left + bottomLeft, bounds.Bottom);
        if (bottomLeft > 0)
            shape.ArcTo(bounds.Left + bottomLeft, bounds.Bottom - bottomLeft, bottomLeft,
                Math.PI / 2, Math.PI / 2);
        if (topLeft > 0)
        {
            shape.LineTo(bounds.Left, bounds.Top + topLeft);
            shape.ArcTo(bounds.Left + topLeft, bounds.Top + topLeft, topLeft,
                Math.PI, Math.PI / 2);
        }
        shape.Close();
        return AppendShape(shape);
    }
    private DrawingPathBuilder AddEllipticalRoundedRectangle(Rect bounds, CornerRadius r)
    {
        var x = new[] { Math.Max(0, r.TopLeft), Math.Max(0, r.TopRight), Math.Max(0, r.BottomRight), Math.Max(0, r.BottomLeft) };
        var y = new[] { Math.Max(0, r.TopLeftY), Math.Max(0, r.TopRightY), Math.Max(0, r.BottomRightY), Math.Max(0, r.BottomLeftY) };
        foreach (var v in y) if (double.IsNaN(v) || double.IsInfinity(v)) throw new ArgumentOutOfRangeException(nameof(r));
        for (var i = 0; i < 4; i++) if (x[i] == 0 || y[i] == 0) x[i] = y[i] = 0;
        var scale = Math.Min(Math.Min(CornerScale(bounds.Width, x[0], x[1]), CornerScale(bounds.Width, x[3], x[2])),
            Math.Min(CornerScale(bounds.Height, y[0], y[3]), CornerScale(bounds.Height, y[1], y[2])));
        for (var i = 0; i < 4; i++) { x[i] *= scale; y[i] *= scale; }
        const double k = .5522847498307936;
        var s = new DrawingPathBuilder().MoveTo(bounds.Left + x[0], bounds.Top).LineTo(bounds.Right - x[1], bounds.Top);
        s.CubicTo(bounds.Right - x[1] * (1-k), bounds.Top, bounds.Right, bounds.Top + y[1] * (1-k), bounds.Right, bounds.Top + y[1]);
        s.LineTo(bounds.Right, bounds.Bottom - y[2]).CubicTo(bounds.Right, bounds.Bottom - y[2] * (1-k), bounds.Right - x[2] * (1-k), bounds.Bottom, bounds.Right - x[2], bounds.Bottom);
        s.LineTo(bounds.Left + x[3], bounds.Bottom).CubicTo(bounds.Left + x[3] * (1-k), bounds.Bottom, bounds.Left, bounds.Bottom - y[3] * (1-k), bounds.Left, bounds.Bottom - y[3]);
        s.LineTo(bounds.Left, bounds.Top + y[0]).CubicTo(bounds.Left, bounds.Top + y[0] * (1-k), bounds.Left + x[0] * (1-k), bounds.Top, bounds.Left + x[0], bounds.Top).Close();
        return AppendShape(s);
    }
    public DrawingPathBuilder CubicTo(double x1, double y1, double x2, double y2, double x, double y)
    {
        RequireFigure();
        _commands.Add(new(DrawingPathCommandKind.CubicTo, Point(x1, y1), Point(x2, y2), Point(x, y)));
        return this;
    }
    public DrawingPathBuilder Close()
    {
        RequireFigure();
        _commands.Add(new(DrawingPathCommandKind.Close));
        _open = false;
        return this;
    }
    public DrawingPath Build() => new(_commands.ToArray());
    private void RequireFigure()
    {
        if (!_open) throw new InvalidOperationException("Start a path figure with MoveTo.");
    }
    private static Point Point(double x, double y)
    {
        if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y))
            throw new ArgumentOutOfRangeException("point");
        return new Point(x, y);
    }
    private Point CurrentPoint()
    {
        var command = _commands[^1];
        return command.Kind == DrawingPathCommandKind.CubicTo ? command.P3 : command.P1;
    }
    private static double QuadraticControl(double endpoint, double control)
    {
        const double amount = 2d / 3d;
        return Math.Sign(endpoint) == Math.Sign(control)
            ? endpoint + (control - endpoint) * amount
            : endpoint * (1 - amount) + control * amount;
    }
    private static Point EllipsePoint(Point center, double radiusX, double radiusY,
        double cosineRotation, double sineRotation, double angle)
    {
        var cosine = SnapUnit(Math.Cos(angle));
        var sine = SnapUnit(Math.Sin(angle));
        return Point(center.X + cosineRotation * radiusX * cosine -
                sineRotation * radiusY * sine,
            center.Y + sineRotation * radiusX * cosine +
                cosineRotation * radiusY * sine);
    }
    private static Point EllipseTangent(double radiusX, double radiusY,
        double cosineRotation, double sineRotation, double angle)
    {
        var cosine = SnapUnit(Math.Cos(angle));
        var sine = SnapUnit(Math.Sin(angle));
        return Point(-cosineRotation * radiusX * sine - sineRotation * radiusY * cosine,
            -sineRotation * radiusX * sine + cosineRotation * radiusY * cosine);
    }
    private static double SnapUnit(double value)
    {
        const double epsilon = 1e-15;
        if (Math.Abs(value) <= epsilon) return 0;
        if (Math.Abs(value - 1) <= epsilon) return 1;
        if (Math.Abs(value + 1) <= epsilon) return -1;
        return value;
    }
    private DrawingPathBuilder AppendShape(DrawingPathBuilder shape)
    {
        _commands.AddRange(shape._commands);
        _open = false;
        return this;
    }
    private static void ValidateShapeBounds(Rect bounds)
    {
        if (!Finite(bounds.X) || !Finite(bounds.Y) || !Finite(bounds.Width) ||
            !Finite(bounds.Height) || bounds.Width <= 0 || bounds.Height <= 0 ||
            !Finite(bounds.Right) || !Finite(bounds.Bottom))
            throw new ArgumentOutOfRangeException(nameof(bounds));
    }
    private static void ValidateCornerRadii(CornerRadius cornerRadius)
    {
        if (!Finite(cornerRadius.TopLeft) || !Finite(cornerRadius.TopRight) ||
            !Finite(cornerRadius.BottomRight) || !Finite(cornerRadius.BottomLeft) || !Finite(cornerRadius.TopLeftY) || !Finite(cornerRadius.TopRightY) || !Finite(cornerRadius.BottomRightY) || !Finite(cornerRadius.BottomLeftY))
            throw new ArgumentOutOfRangeException(nameof(cornerRadius));
    }
    private static double CornerScale(double available, double first, double second)
    {
        var maximum = Math.Max(first, second);
        if (maximum == 0) return 1;
        var normalizedSum = first / maximum + second / maximum;
        return Math.Min(1, (available / maximum) / normalizedSum);
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
