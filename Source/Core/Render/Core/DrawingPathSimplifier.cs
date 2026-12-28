namespace MicroSugar.Mxui.Rendering;

internal static class DrawingPathSimplifier
{
    internal static DrawingPath Simplify(DrawingPath path, double topologyTolerance,
        int maximumSegments)
    {
        if (!IsFinite(topologyTolerance) || topologyTolerance <= 0)
            throw new ArgumentOutOfRangeException(nameof(topologyTolerance));
        if (maximumSegments <= 0) throw new ArgumentOutOfRangeException(nameof(maximumSegments));

        var figures = ReadFigures(path.Commands, maximumSegments);
        var builder = new DrawingPathBuilder();
        for (var figureIndex = 0; figureIndex < figures.Count; figureIndex++)
        {
            var figure = figures[figureIndex];
            var points = SimplifyPoints(figure.Points, figure.Closed, topologyTolerance);
            builder.MoveTo(points[0].X, points[0].Y);
            for (var pointIndex = 1; pointIndex < points.Count; pointIndex++)
                builder.LineTo(points[pointIndex].X, points[pointIndex].Y);
            if (figure.Closed) builder.Close();
        }
        return builder.Build();
    }

    private static List<LineFigure> ReadFigures(IReadOnlyList<DrawingPathCommand> commands,
        int maximumSegments)
    {
        var figures = new List<LineFigure>();
        LineFigure? figure = null;
        var segmentCount = 0;
        for (var i = 0; i < commands.Count; i++)
        {
            var command = commands[i];
            switch (command.Kind)
            {
                case DrawingPathCommandKind.MoveTo:
                    if (figure is not null) figures.Add(figure);
                    figure = new LineFigure(command.P1);
                    break;
                case DrawingPathCommandKind.LineTo:
                    EnsureSegmentBudget(++segmentCount, maximumSegments);
                    figure!.Points.Add(command.P1);
                    break;
                case DrawingPathCommandKind.CubicTo:
                    throw new InvalidOperationException(
                        "Simplify accepts line-only paths. Call Flatten before Simplify.");
                case DrawingPathCommandKind.Close:
                    EnsureSegmentBudget(++segmentCount, maximumSegments);
                    figure!.Closed = true;
                    break;
                default:
                    throw new InvalidOperationException("Unknown path command kind.");
            }
        }
        if (figure is not null) figures.Add(figure);
        return figures;
    }

    private static List<Point> SimplifyPoints(IReadOnlyList<Point> source, bool closed,
        double tolerance)
    {
        var points = new List<Point>(source.Count);
        for (var i = 0; i < source.Count; i++)
        {
            points.Add(source[i]);
            RemoveRedundantTail(points, tolerance);
        }

        if (!closed)
        {
            if (points.Count == 2 && points[0].Equals(points[1])) points.RemoveAt(1);
            return points;
        }

        if (points.Count > 1 && AreNear(points[points.Count - 1], points[0], tolerance))
            points.RemoveAt(points.Count - 1);

        var changed = true;
        while (changed && points.Count >= 3)
        {
            changed = false;
            if (CanRemove(points[0], points[1], points[2], tolerance))
            {
                points.RemoveAt(1);
                changed = true;
            }
            if (points.Count >= 3 && CanRemove(points[points.Count - 2],
                points[points.Count - 1], points[0], tolerance))
            {
                points.RemoveAt(points.Count - 1);
                changed = true;
            }
        }
        return points;
    }

    private static void RemoveRedundantTail(List<Point> points, double tolerance)
    {
        while (points.Count >= 3)
        {
            var last = points.Count - 1;
            if (!CanRemove(points[last - 2], points[last - 1], points[last], tolerance)) return;
            points.RemoveAt(last - 1);
        }
    }

    private static bool CanRemove(Point previous, Point current, Point next, double tolerance)
    {
        if (AreNear(previous, current, tolerance) || AreNear(current, next, tolerance)) return true;

        var scale = Math.Max(1d, MaxAbs(previous, current, next));
        var ax = previous.X / scale;
        var ay = previous.Y / scale;
        var bx = current.X / scale;
        var by = current.Y / scale;
        var cx = next.X / scale;
        var cy = next.Y / scale;
        var dx = cx - ax;
        var dy = cy - ay;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared == 0) return false;
        var projection = ((bx - ax) * dx + (by - ay) * dy) / lengthSquared;
        if (projection < 0 || projection > 1) return false;
        var cross = Math.Abs(dx * (by - ay) - dy * (bx - ax));
        return cross <= tolerance / scale * Math.Sqrt(lengthSquared);
    }

    private static bool AreNear(Point first, Point second, double tolerance)
    {
        var scale = Math.Max(1d, Math.Max(
            Math.Max(Math.Abs(first.X), Math.Abs(first.Y)),
            Math.Max(Math.Abs(second.X), Math.Abs(second.Y))));
        var dx = first.X / scale - second.X / scale;
        var dy = first.Y / scale - second.Y / scale;
        var scaledTolerance = tolerance / scale;
        return dx * dx + dy * dy <= scaledTolerance * scaledTolerance;
    }

    private static double MaxAbs(Point first, Point second, Point third) => Math.Max(
        Math.Max(Math.Abs(first.X), Math.Abs(first.Y)),
        Math.Max(Math.Max(Math.Abs(second.X), Math.Abs(second.Y)),
            Math.Max(Math.Abs(third.X), Math.Abs(third.Y))));

    private static void EnsureSegmentBudget(int segmentCount, int maximumSegments)
    {
        if (segmentCount > maximumSegments)
            throw new InvalidOperationException(
                "Path simplification exceeded maximumSegments. Increase maximumSegments or simplify the source path in smaller parts.");
    }

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    private sealed class LineFigure
    {
        internal LineFigure(Point start) => Points = new List<Point> { start };
        internal List<Point> Points { get; }
        internal bool Closed { get; set; }
    }
}
