namespace MicroSugar.Mxui.Rendering;

internal static class DrawingPathStrokeOutline
{
    internal static DrawingPath Create(DrawingPath path, DrawingStrokeStyle style,
        double flatteningTolerance, double topologyTolerance, int maximumCenterlineSegments,
        int maximumPrimitiveSegments, int maximumIntersections)
    {
        ValidateArguments(path, style, flatteningTolerance, maximumCenterlineSegments,
            maximumPrimitiveSegments);
        if (!IsFinite(topologyTolerance) || topologyTolerance <= 0)
            throw new ArgumentOutOfRangeException(nameof(topologyTolerance));
        if (maximumIntersections <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumIntersections));

        var primitives = CreatePrimitives(path, style, flatteningTolerance,
            maximumCenterlineSegments, maximumPrimitiveSegments);
        var empty = new DrawingPathBuilder().Build();
        return DrawingPathBoolean.Combine(primitives, empty, DrawingPathBooleanOperation.Union,
            DrawingFillRule.NonZero, DrawingFillRule.NonZero, flatteningTolerance,
            topologyTolerance, maximumPrimitiveSegments, maximumIntersections);
    }

    internal static DrawingPath CreatePrimitives(DrawingPath path, DrawingStrokeStyle style,
        double flatteningTolerance, int maximumCenterlineSegments, int maximumPrimitiveSegments)
    {
        if (style is null) throw new ArgumentNullException(nameof(style));
        return style.DashPattern.Count == 0
            ? CreateSolid(path, style, flatteningTolerance, maximumCenterlineSegments,
                maximumPrimitiveSegments)
            : CreateDashed(path, style, flatteningTolerance, maximumCenterlineSegments,
                maximumPrimitiveSegments);
    }

    internal static DrawingPath CreateSolid(DrawingPath path, DrawingStrokeStyle style,
        double flatteningTolerance, int maximumCenterlineSegments, int maximumPrimitiveSegments)
    {
        ValidateArguments(path, style, flatteningTolerance, maximumCenterlineSegments,
            maximumPrimitiveSegments);
        if (style.DashPattern.Count != 0)
            throw new NotSupportedException("Dashed stroke outlines are implemented in a later stage.");

        var figures = FlattenCenterline(path, flatteningTolerance, maximumCenterlineSegments);
        var output = new DrawingPathBuilder();
        var generatedSegments = 0;
        for (var figureIndex = 0; figureIndex < figures.Count; figureIndex++)
        {
            var figure = figures[figureIndex];
            var segmentCount = figure.Closed ? figure.Points.Count : figure.Points.Count - 1;
            var segments = new List<CenterlineSegment>(Math.Max(0, segmentCount));
            for (var segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
            {
                var start = figure.Points[segmentIndex];
                var end = figure.Points[(segmentIndex + 1) % figure.Points.Count];
                if (TryCreateCenterlineSegment(start, end, out var segment)) segments.Add(segment);
            }
            if (segments.Count == 0) continue;

            var radius = style.Width / 2;
            for (var segmentIndex = 0; segmentIndex < segments.Count; segmentIndex++)
            {
                var segment = segments[segmentIndex];
                var startExtension = !figure.Closed && segmentIndex == 0 &&
                    style.Cap == DrawingLineCap.Square ? radius : 0;
                var endExtension = !figure.Closed && segmentIndex == segments.Count - 1 &&
                    style.Cap == DrawingLineCap.Square ? radius : 0;
                AppendRectangle(output, segment, radius, startExtension, endExtension,
                    ref generatedSegments, maximumPrimitiveSegments);
            }

            for (var segmentIndex = 1; segmentIndex < segments.Count; segmentIndex++)
                AppendJoin(output, segments[segmentIndex - 1], segments[segmentIndex], radius,
                    style.Join, style.MiterLimit, flatteningTolerance, ref generatedSegments,
                    maximumPrimitiveSegments);
            if (figure.Closed && segments.Count > 1)
                AppendJoin(output, segments[segments.Count - 1], segments[0], radius,
                    style.Join, style.MiterLimit, flatteningTolerance, ref generatedSegments,
                    maximumPrimitiveSegments);

            if (!figure.Closed && style.Cap == DrawingLineCap.Round)
            {
                AppendCircle(output, segments[0].Start, radius, flatteningTolerance,
                    ref generatedSegments, maximumPrimitiveSegments);
                AppendCircle(output, segments[segments.Count - 1].End, radius,
                    flatteningTolerance, ref generatedSegments, maximumPrimitiveSegments);
            }
        }
        return output.Build();
    }

    private static DrawingPath CreateDashed(DrawingPath path, DrawingStrokeStyle style,
        double flatteningTolerance, int maximumCenterlineSegments, int maximumPrimitiveSegments)
    {
        ValidateArguments(path, style, flatteningTolerance, maximumCenterlineSegments,
            maximumPrimitiveSegments);
        if (style.DashPattern.Count == 0)
            throw new ArgumentException("A dashed stroke requires a non-empty dash pattern.",
                nameof(style));

        var figures = FlattenCenterline(path, flatteningTolerance, maximumCenterlineSegments);
        var output = new DrawingPathBuilder();
        var generatedSegments = 0;
        var radius = style.Width / 2;
        for (var figureIndex = 0; figureIndex < figures.Count; figureIndex++)
        {
            var figure = figures[figureIndex];
            var segmentCount = figure.Closed ? figure.Points.Count : figure.Points.Count - 1;
            var centerline = new List<CenterlineSegment>(Math.Max(0, segmentCount));
            for (var segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
            {
                var start = figure.Points[segmentIndex];
                var end = figure.Points[(segmentIndex + 1) % figure.Points.Count];
                if (TryCreateCenterlineSegment(start, end, out var segment))
                    centerline.Add(segment);
            }

            var runs = BuildDashRuns(centerline, figure.Closed, style, maximumPrimitiveSegments);
            for (var runIndex = 0; runIndex < runs.Count; runIndex++)
                AppendRun(output, runs[runIndex], radius, style, flatteningTolerance,
                    ref generatedSegments, maximumPrimitiveSegments);
        }
        return output.Build();
    }

    internal static DrawingPath CreateSingleSegment(DrawingPath path, DrawingStrokeStyle style,
        double flatteningTolerance, int maximumCenterlineSegments, int maximumPrimitiveSegments)
    {
        ValidateArguments(path, style, flatteningTolerance, maximumCenterlineSegments,
            maximumPrimitiveSegments);
        if (style.DashPattern.Count != 0)
            throw new NotSupportedException("Dashed stroke outlines are implemented in a later stage.");

        var figures = FlattenCenterline(path, flatteningTolerance, maximumCenterlineSegments);
        var found = false;
        var start = default(Point);
        var end = default(Point);
        for (var figureIndex = 0; figureIndex < figures.Count; figureIndex++)
        {
            var figure = figures[figureIndex];
            var segmentCount = figure.Closed ? figure.Points.Count : figure.Points.Count - 1;
            for (var segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
            {
                var candidateStart = figure.Points[segmentIndex];
                var candidateEnd = figure.Points[(segmentIndex + 1) % figure.Points.Count];
                if (candidateStart.Equals(candidateEnd)) continue;
                if (found)
                    throw new NotSupportedException(
                        "Multiple non-zero centerline segments are implemented in a later stage.");
                found = true;
                start = candidateStart;
                end = candidateEnd;
            }
        }

        if (!found) return new DrawingPathBuilder().Build();
        return CreateSegmentPrimitive(start, end, style.Width / 2, style.Cap,
            flatteningTolerance, maximumPrimitiveSegments);
    }

    private static void ValidateArguments(DrawingPath path, DrawingStrokeStyle style,
        double flatteningTolerance, int maximumCenterlineSegments, int maximumPrimitiveSegments)
    {
        if (path is null) throw new ArgumentNullException(nameof(path));
        if (style is null) throw new ArgumentNullException(nameof(style));
        if (!IsFinite(flatteningTolerance) || flatteningTolerance <= 0)
            throw new ArgumentOutOfRangeException(nameof(flatteningTolerance));
        if (maximumCenterlineSegments <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumCenterlineSegments));
        if (maximumPrimitiveSegments <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumPrimitiveSegments));
    }

    private static IReadOnlyList<DrawingPathHitTest.FlattenedFigure> FlattenCenterline(
        DrawingPath path, double flatteningTolerance, int maximumCenterlineSegments)
    {
        try
        {
            return DrawingPathHitTest.Flatten(path.Commands, flatteningTolerance,
                maximumCenterlineSegments);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException(
                "Stroke outline generation exceeded maximumCenterlineSegments. Increase the budget or use a larger flatteningTolerance.",
                exception);
        }
    }

    private static DrawingPath CreateSegmentPrimitive(Point start, Point end, double radius,
        DrawingLineCap cap, double tolerance, int maximumPrimitiveSegments)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length == 0 || double.IsInfinity(length))
            throw new ArgumentOutOfRangeException(nameof(end),
                "The stroke centerline produces a non-finite segment length.");
        var ux = dx / length;
        var uy = dy / length;
        var nx = -uy * radius;
        var ny = ux * radius;

        return cap switch
        {
            DrawingLineCap.Flat => CreateRectangle(start, end, ux, uy, nx, ny, 0, 0,
                maximumPrimitiveSegments),
            DrawingLineCap.Square => CreateRectangle(start, end, ux, uy, nx, ny, radius, radius,
                maximumPrimitiveSegments),
            DrawingLineCap.Round => CreateRoundCapsule(start, end, radius, ux, uy, tolerance,
                maximumPrimitiveSegments),
            _ => throw new ArgumentOutOfRangeException(nameof(cap))
        };
    }

    private static DrawingPath CreateRectangle(Point start, Point end, double ux, double uy,
        double nx, double ny, double startExtension, double endExtension,
        int maximumPrimitiveSegments)
    {
        EnsurePrimitiveBudget(4, maximumPrimitiveSegments);
        var startX = start.X - ux * startExtension;
        var startY = start.Y - uy * startExtension;
        var endX = end.X + ux * endExtension;
        var endY = end.Y + uy * endExtension;
        return BuildClosedPolygon(new[]
        {
            FinitePoint(startX + nx, startY + ny),
            FinitePoint(startX - nx, startY - ny),
            FinitePoint(endX - nx, endY - ny),
            FinitePoint(endX + nx, endY + ny)
        });
    }

    private static DrawingPath CreateRoundCapsule(Point start, Point end, double radius,
        double ux, double uy, double tolerance, int maximumPrimitiveSegments)
    {
        var arcSegments = GetSemicircleSegmentCount(radius, tolerance, maximumPrimitiveSegments);
        var requiredSegments = checked(arcSegments * 2 + 2);
        EnsurePrimitiveBudget(requiredSegments, maximumPrimitiveSegments);
        var points = new Point[requiredSegments];
        var directionAngle = Math.Atan2(uy, ux);
        var index = 0;

        for (var step = 0; step <= arcSegments; step++)
        {
            var angle = directionAngle + Math.PI / 2 + Math.PI * step / arcSegments;
            points[index++] = ArcPoint(start, radius, angle);
        }
        points[index++] = ArcPoint(end, radius, directionAngle - Math.PI / 2);
        for (var step = 1; step <= arcSegments; step++)
        {
            var angle = directionAngle - Math.PI / 2 + Math.PI * step / arcSegments;
            points[index++] = ArcPoint(end, radius, angle);
        }
        return BuildClosedPolygon(points);
    }

    private static void AppendRectangle(DrawingPathBuilder output, CenterlineSegment segment,
        double radius, double startExtension, double endExtension, ref int generatedSegments,
        int maximumPrimitiveSegments)
    {
        EnsureAdditionalPrimitiveBudget(4, ref generatedSegments, maximumPrimitiveSegments);
        var nx = -segment.UnitY * radius;
        var ny = segment.UnitX * radius;
        var startX = segment.Start.X - segment.UnitX * startExtension;
        var startY = segment.Start.Y - segment.UnitY * startExtension;
        var endX = segment.End.X + segment.UnitX * endExtension;
        var endY = segment.End.Y + segment.UnitY * endExtension;
        AppendClosedPolygon(output, new[]
        {
            FinitePoint(startX + nx, startY + ny),
            FinitePoint(startX - nx, startY - ny),
            FinitePoint(endX - nx, endY - ny),
            FinitePoint(endX + nx, endY + ny)
        });
    }

    private static void AppendRun(DrawingPathBuilder output, StrokeRun run, double radius,
        DrawingStrokeStyle style, double tolerance, ref int generatedSegments,
        int maximumPrimitiveSegments)
    {
        for (var i = 0; i < run.Segments.Count; i++)
            AppendRectangle(output, run.Segments[i], radius,
                !run.Closed && i == 0 && style.Cap == DrawingLineCap.Square ? radius : 0,
                !run.Closed && i == run.Segments.Count - 1 && style.Cap == DrawingLineCap.Square ? radius : 0, ref generatedSegments,
                maximumPrimitiveSegments);
        for (var i = 1; i < run.Segments.Count; i++)
            AppendJoin(output, run.Segments[i - 1], run.Segments[i], radius, style.Join, style.MiterLimit, tolerance,
                ref generatedSegments, maximumPrimitiveSegments);
        if (run.Closed && run.Segments.Count > 1)
            AppendJoin(output, run.Segments[^1], run.Segments[0], radius, style.Join, style.MiterLimit, tolerance,
                ref generatedSegments, maximumPrimitiveSegments);
        if (!run.Closed && run.Segments.Count > 0 && style.Cap == DrawingLineCap.Round)
        {
            AppendCircle(output, run.Segments[0].Start, radius, tolerance,
                ref generatedSegments, maximumPrimitiveSegments);
            AppendCircle(output, run.Segments[^1].End, radius, tolerance,
                ref generatedSegments, maximumPrimitiveSegments);
        }
    }

    private static List<StrokeRun> BuildDashRuns(IReadOnlyList<CenterlineSegment> centerline,
        bool closed, DrawingStrokeStyle style, int maximumPrimitiveSegments)
    {
        var runs = new List<StrokeRun>();
        if (centerline.Count == 0) return runs;

        var dashIndex = 0;
        var dashPosition = style.DashOffset;
        while (dashPosition >= style.DashPattern[dashIndex])
        {
            dashPosition -= style.DashPattern[dashIndex];
            dashIndex = (dashIndex + 1) % style.DashPattern.Count;
        }
        var dashRemaining = style.DashPattern[dashIndex] - dashPosition;
        var startsPainted = dashIndex % 2 == 0;
        var endsPainted = false;
        StrokeRun? current = null;
        var intervals = 0;

        for (var segmentIndex = 0; segmentIndex < centerline.Count; segmentIndex++)
        {
            var source = centerline[segmentIndex];
            var consumed = 0d;
            while (consumed < source.Length)
            {
                if (++intervals > maximumPrimitiveSegments)
                    throw PrimitiveBudgetExceeded();
                var step = Math.Min(source.Length - consumed, dashRemaining);
                if (consumed + step <= consumed)
                    throw new InvalidOperationException("Dash interval is too small to advance the centerline.");
                var painted = dashIndex % 2 == 0;
                if (painted && step > 0)
                {
                    current ??= AddRun(runs);
                    var start = Interpolate(source.Start, source.End, consumed / source.Length);
                    var end = Interpolate(source.Start, source.End,
                        (consumed + step) / source.Length);
                    if (TryCreateCenterlineSegment(start, end, out var piece))
                        current.Segments.Add(piece);
                }

                consumed += step;
                dashRemaining -= step;
                var epsilon = Math.Max(1d, Math.Max(source.Length, dashRemaining)) * 1e-12;
                if (source.Length - consumed <= epsilon) consumed = source.Length;
                endsPainted = painted;

                if (dashRemaining <= epsilon)
                {
                    dashIndex = (dashIndex + 1) % style.DashPattern.Count;
                    dashRemaining = style.DashPattern[dashIndex];
                    if (dashIndex % 2 != 0) current = null;
                }
            }
        }

        runs.RemoveAll(run => run.Segments.Count == 0);
        if (closed && startsPainted && endsPainted && runs.Count != 0)
        {
            if (runs.Count == 1)
                runs[0].Closed = true;
            else
            {
                var first = runs[0];
                var last = runs[^1];
                last.Segments.AddRange(first.Segments);
                runs.RemoveAt(0);
            }
        }
        return runs;
    }

    private static StrokeRun AddRun(List<StrokeRun> runs)
    {
        var run = new StrokeRun();
        runs.Add(run);
        return run;
    }

    private static Point Interpolate(Point start, Point end, double amount)
    {
        if (amount <= 0) return start;
        if (amount >= 1) return end;
        return FinitePoint(start.X + (end.X - start.X) * amount,
            start.Y + (end.Y - start.Y) * amount);
    }

    private static void AppendJoin(DrawingPathBuilder output, CenterlineSegment incoming,
        CenterlineSegment outgoing, double radius, DrawingLineJoin join, double miterLimit, double tolerance,
        ref int generatedSegments, int maximumPrimitiveSegments)
    {
        var center = incoming.End;
        if (join == DrawingLineJoin.Round)
        {
            AppendCircle(output, center, radius, tolerance, ref generatedSegments,
                maximumPrimitiveSegments);
            return;
        }

        var cross = incoming.UnitX * outgoing.UnitY - incoming.UnitY * outgoing.UnitX;
        if (cross == 0) return;
        var side = cross > 0 ? 1d : -1d;
        var first = FinitePoint(center.X + side * incoming.UnitY * radius,
            center.Y - side * incoming.UnitX * radius);
        var second = FinitePoint(center.X + side * outgoing.UnitY * radius,
            center.Y - side * outgoing.UnitX * radius);
        if (join == DrawingLineJoin.Miter)
        {
            var dot = incoming.UnitX * outgoing.UnitX + incoming.UnitY * outgoing.UnitY;
            var denominator = 1 + dot;
            // The bisector intersection avoids division by the very small cross
            // product of nearly parallel edges. A reversal has no finite tip.
            if (denominator > 0 && Math.Sqrt(2 / denominator) <= miterLimit)
            {
                var tip = FinitePoint(center.X + (first.X - center.X + second.X - center.X) / denominator,
                    center.Y + (first.Y - center.Y + second.Y - center.Y) / denominator);
                EnsureAdditionalPrimitiveBudget(4, ref generatedSegments, maximumPrimitiveSegments);
                AppendClosedPolygon(output, new[] { center, first, tip, second });
                return;
            }
        }
        EnsureAdditionalPrimitiveBudget(3, ref generatedSegments, maximumPrimitiveSegments);
        AppendClosedPolygon(output, new[] { center, first, second });
    }

    private static void AppendCircle(DrawingPathBuilder output, Point center, double radius,
        double tolerance, ref int generatedSegments, int maximumPrimitiveSegments)
    {
        var segmentCount = GetCircleSegmentCount(radius, tolerance,
            maximumPrimitiveSegments - generatedSegments);
        EnsureAdditionalPrimitiveBudget(segmentCount, ref generatedSegments,
            maximumPrimitiveSegments);
        var points = new Point[segmentCount];
        for (var i = 0; i < segmentCount; i++)
            points[i] = ArcPoint(center, radius, Math.PI * 2 * i / segmentCount);
        AppendClosedPolygon(output, points);
    }

    private static int GetCircleSegmentCount(double radius, double tolerance,
        int remainingPrimitiveSegments)
    {
        var cosine = Math.Max(-1d, Math.Min(1d, 1 - tolerance / radius));
        var maximumAngle = 2 * Math.Acos(cosine);
        if (maximumAngle == 0) throw PrimitiveBudgetExceeded();
        var required = Math.Max(4d, Math.Ceiling(Math.PI * 2 / maximumAngle));
        if (required > remainingPrimitiveSegments || required > int.MaxValue)
            throw PrimitiveBudgetExceeded();
        return (int)required;
    }

    private static bool TryCreateCenterlineSegment(Point start, Point end,
        out CenterlineSegment segment)
    {
        var scale = Math.Max(1d, Math.Max(
            Math.Max(Math.Abs(start.X), Math.Abs(start.Y)),
            Math.Max(Math.Abs(end.X), Math.Abs(end.Y))));
        var dx = end.X / scale - start.X / scale;
        var dy = end.Y / scale - start.Y / scale;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length == 0)
        {
            segment = default;
            return false;
        }
        var actualLength = length * scale;
        if (!IsFinite(actualLength))
            throw new ArgumentOutOfRangeException(nameof(end),
                "The stroke centerline produces a non-finite segment length.");
        segment = new CenterlineSegment(start, end, dx / length, dy / length, actualLength);
        return true;
    }

    private static int GetSemicircleSegmentCount(double radius, double tolerance,
        int maximumPrimitiveSegments)
    {
        var cosine = Math.Max(-1d, Math.Min(1d, 1 - tolerance / radius));
        var maximumAngle = 2 * Math.Acos(cosine);
        if (maximumAngle == 0)
            throw PrimitiveBudgetExceeded();
        var required = Math.Max(2d, Math.Ceiling(Math.PI / maximumAngle));
        if (required > (maximumPrimitiveSegments - 2d) / 2d || required > int.MaxValue)
            throw PrimitiveBudgetExceeded();
        return (int)required;
    }

    private static DrawingPath BuildClosedPolygon(IReadOnlyList<Point> points)
    {
        var builder = new DrawingPathBuilder().MoveTo(points[0].X, points[0].Y);
        for (var i = 1; i < points.Count; i++) builder.LineTo(points[i].X, points[i].Y);
        return builder.Close().Build();
    }

    private static void AppendClosedPolygon(DrawingPathBuilder builder, IReadOnlyList<Point> points)
    {
        // NonZero must express a union even at right-turn bevels and foldbacks.
        // All stroke primitives use the same winding; renderers fill one compound path.
        var scale = 1d;
        for (var i = 0; i < points.Count; i++)
            scale = Math.Max(scale, Math.Max(Math.Abs(points[i].X), Math.Abs(points[i].Y)));
        var area = 0d;
        var originX = points[0].X / scale; var originY = points[0].Y / scale;
        for (var i = 1; i + 1 < points.Count; i++)
            area += (points[i].X / scale - originX) * (points[i + 1].Y / scale - originY) -
                (points[i].Y / scale - originY) * (points[i + 1].X / scale - originX);
        builder.MoveTo(points[0].X, points[0].Y);
        if (area < 0)
            for (var i = points.Count - 1; i > 0; i--) builder.LineTo(points[i].X, points[i].Y);
        else
            for (var i = 1; i < points.Count; i++) builder.LineTo(points[i].X, points[i].Y);
        builder.Close();
    }

    private static Point ArcPoint(Point center, double radius, double angle) => FinitePoint(
        center.X + Math.Cos(angle) * radius,
        center.Y + Math.Sin(angle) * radius);

    private static Point FinitePoint(double x, double y)
    {
        if (!IsFinite(x) || !IsFinite(y))
            throw new ArgumentOutOfRangeException("style",
                "The stroke width produces a non-finite outline coordinate.");
        return new Point(x, y);
    }

    private static void EnsurePrimitiveBudget(int segmentCount, int maximumPrimitiveSegments)
    {
        if (segmentCount > maximumPrimitiveSegments) throw PrimitiveBudgetExceeded();
    }

    private static void EnsureAdditionalPrimitiveBudget(int additionalSegments,
        ref int generatedSegments, int maximumPrimitiveSegments)
    {
        if (additionalSegments > maximumPrimitiveSegments - generatedSegments)
            throw PrimitiveBudgetExceeded();
        generatedSegments += additionalSegments;
    }

    private static InvalidOperationException PrimitiveBudgetExceeded() => new(
        "Stroke outline generation exceeded maximumPrimitiveSegments. Increase the budget or use a larger flatteningTolerance.");

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    private readonly struct CenterlineSegment
    {
        internal CenterlineSegment(Point start, Point end, double unitX, double unitY,
            double length)
        {
            Start = start;
            End = end;
            UnitX = unitX;
            UnitY = unitY;
            Length = length;
        }

        internal Point Start { get; }
        internal Point End { get; }
        internal double UnitX { get; }
        internal double UnitY { get; }
        internal double Length { get; }
    }

    private sealed class StrokeRun
    {
        internal List<CenterlineSegment> Segments { get; } = new();
        internal bool Closed { get; set; }
    }
}
