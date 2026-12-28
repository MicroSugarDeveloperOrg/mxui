namespace MicroSugar.Mxui.Rendering;

internal static class DrawingPathBoolean
{
    internal static DrawingPath Combine(DrawingPath first, DrawingPath other,
        DrawingPathBooleanOperation operation, DrawingFillRule firstRule, DrawingFillRule otherRule,
        double flatteningTolerance, double topologyTolerance, int maximumSegments,
        int maximumIntersections)
    {
        if (other is null) throw new ArgumentNullException(nameof(other));
        ValidateOperation(operation);
        ValidateRule(firstRule, nameof(firstRule));
        ValidateRule(otherRule, nameof(otherRule));
        ValidateTolerance(flatteningTolerance, nameof(flatteningTolerance));
        ValidateTolerance(topologyTolerance, nameof(topologyTolerance));
        if (maximumSegments <= 0) throw new ArgumentOutOfRangeException(nameof(maximumSegments));
        if (maximumIntersections <= 0) throw new ArgumentOutOfRangeException(nameof(maximumIntersections));

        var firstSegments = BuildSegments(first.Commands, flatteningTolerance, topologyTolerance,
            maximumSegments);
        var remainingSegments = maximumSegments - firstSegments.Count;
        var otherSegments = BuildSegments(other.Commands, flatteningTolerance, topologyTolerance,
            Math.Max(1, remainingSegments));
        if (firstSegments.Count + otherSegments.Count > maximumSegments)
            throw SegmentBudgetExceeded();
        var all = new List<SourceSegment>(firstSegments.Count + otherSegments.Count);
        all.AddRange(firstSegments);
        all.AddRange(otherSegments);
        if (all.Count == 0) return new DrawingPathBuilder().Build();

        SplitAtIntersections(all, topologyTolerance, maximumIntersections);
        var boundary = SelectBoundary(all, firstSegments, otherSegments, operation,
            firstRule, otherRule, topologyTolerance);
        var contours = TraceContours(boundary, topologyTolerance);
        NormalizeContours(contours, topologyTolerance);

        var builder = new DrawingPathBuilder();
        foreach (var contour in contours)
        {
            builder.MoveTo(contour[0].X, contour[0].Y);
            for (var i = 1; i < contour.Count; i++) builder.LineTo(contour[i].X, contour[i].Y);
            builder.Close();
        }
        return builder.Build();
    }

    private static List<SourceSegment> BuildSegments(IReadOnlyList<DrawingPathCommand> commands,
        double flatteningTolerance, double topologyTolerance, int maximumSegments)
    {
        var result = new List<SourceSegment>();
        foreach (var figure in DrawingPathHitTest.Flatten(commands, flatteningTolerance, maximumSegments))
        {
            if (figure.Points.Count < 2) continue;
            for (var i = 0; i < figure.Points.Count; i++)
            {
                var start = Snap(figure.Points[i], topologyTolerance);
                var end = Snap(figure.Points[(i + 1) % figure.Points.Count], topologyTolerance);
                if (!start.Equals(end))
                {
                    result.Add(new SourceSegment(start, end));
                    if (result.Count > maximumSegments) throw SegmentBudgetExceeded();
                }
            }
        }
        return result;
    }

    private static void SplitAtIntersections(IReadOnlyList<SourceSegment> segments, double tolerance,
        int maximumIntersections)
    {
        var intersections = 0;
        for (var i = 0; i < segments.Count; i++)
        {
            for (var j = i + 1; j < segments.Count; j++)
            {
                var added = AddIntersections(segments[i], segments[j], tolerance);
                if (added > maximumIntersections - intersections)
                    throw new InvalidOperationException(
                        "Path boolean operation exceeded the intersection budget. Increase maximumIntersections, simplify the paths, or use a larger flatteningTolerance.");
                intersections += added;
            }
        }
    }

    private static int AddIntersections(SourceSegment first, SourceSegment second, double tolerance)
    {
        var rx = first.End.X - first.Start.X;
        var ry = first.End.Y - first.Start.Y;
        var sx = second.End.X - second.Start.X;
        var sy = second.End.Y - second.Start.Y;
        var qpx = second.Start.X - first.Start.X;
        var qpy = second.Start.Y - first.Start.Y;
        var cross = Cross(rx, ry, sx, sy);
        var firstLength = Length(rx, ry);
        var secondLength = Length(sx, sy);
        var crossTolerance = tolerance * (firstLength + secondLength);

        if (Math.Abs(cross) > crossTolerance)
        {
            var firstParameter = Cross(qpx, qpy, sx, sy) / cross;
            var secondParameter = Cross(qpx, qpy, rx, ry) / cross;
            var parameterTolerance = tolerance / Math.Max(1d, Math.Min(firstLength, secondLength));
            if (firstParameter >= -parameterTolerance && firstParameter <= 1 + parameterTolerance &&
                secondParameter >= -parameterTolerance && secondParameter <= 1 + parameterTolerance)
            {
                first.Cuts.Add(Clamp01(firstParameter));
                second.Cuts.Add(Clamp01(secondParameter));
                return 1;
            }
            return 0;
        }

        if (Math.Abs(Cross(qpx, qpy, rx, ry)) > tolerance * firstLength) return 0;
        var added = 0;
        if (AddCollinearEndpoint(first, second.Start, tolerance)) added++;
        if (AddCollinearEndpoint(first, second.End, tolerance)) added++;
        if (AddCollinearEndpoint(second, first.Start, tolerance)) added++;
        if (AddCollinearEndpoint(second, first.End, tolerance)) added++;
        return added;
    }

    private static bool AddCollinearEndpoint(SourceSegment segment, Point point, double tolerance)
    {
        var dx = segment.End.X - segment.Start.X;
        var dy = segment.End.Y - segment.Start.Y;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared == 0) return false;
        var parameter = ((point.X - segment.Start.X) * dx +
            (point.Y - segment.Start.Y) * dy) / lengthSquared;
        var parameterTolerance = tolerance / Math.Max(1d, Math.Sqrt(lengthSquared));
        if (parameter >= -parameterTolerance && parameter <= 1 + parameterTolerance)
        {
            segment.Cuts.Add(Clamp01(parameter));
            return true;
        }
        return false;
    }

    private static List<DirectedEdge> SelectBoundary(IReadOnlyList<SourceSegment> all,
        IReadOnlyList<SourceSegment> first, IReadOnlyList<SourceSegment> other,
        DrawingPathBooleanOperation operation, DrawingFillRule firstRule, DrawingFillRule otherRule,
        double tolerance)
    {
        var selected = new Dictionary<EdgeKey, DirectedEdge>();
        foreach (var source in all)
        {
            var cuts = UniqueCuts(source, tolerance);
            for (var i = 0; i < cuts.Count - 1; i++)
            {
                var start = Snap(Interpolate(source.Start, source.End, cuts[i]), tolerance);
                var end = Snap(Interpolate(source.Start, source.End, cuts[i + 1]), tolerance);
                var dx = end.X - start.X;
                var dy = end.Y - start.Y;
                var length = Length(dx, dy);
                if (length <= tolerance) continue;
                var middle = Interpolate(start, end, 0.5);
                // Split points are snapped by up to half a topology cell. Probe farther than that
                // rounding envelope so both samples remain on opposite sides of the atomic edge.
                var offset = tolerance * 0.75;
                var nx = -dy / length * offset;
                var ny = dx / length * offset;
                var left = new Point(middle.X + nx, middle.Y + ny);
                var right = new Point(middle.X - nx, middle.Y - ny);
                var leftResult = Evaluate(operation, Contains(first, left, firstRule),
                    Contains(other, left, otherRule));
                var rightResult = Evaluate(operation, Contains(first, right, firstRule),
                    Contains(other, right, otherRule));
                if (leftResult == rightResult) continue;
                AddBoundary(selected, leftResult ? new DirectedEdge(start, end) : new DirectedEdge(end, start));
            }
        }
        return selected.Values.ToList();
    }

    private static List<double> UniqueCuts(SourceSegment segment, double tolerance)
    {
        segment.Cuts.Sort();
        var result = new List<double>();
        var parameterTolerance = tolerance /
            Math.Max(1d, Length(segment.End.X - segment.Start.X, segment.End.Y - segment.Start.Y));
        foreach (var cut in segment.Cuts)
        {
            if (result.Count == 0 || cut - result[result.Count - 1] > parameterTolerance)
                result.Add(cut);
        }
        if (result.Count == 0 || result[0] != 0) result.Insert(0, 0);
        if (result[result.Count - 1] != 1) result.Add(1);
        return result;
    }

    private static void AddBoundary(IDictionary<EdgeKey, DirectedEdge> edges, DirectedEdge edge)
    {
        var key = new EdgeKey(edge.Start, edge.End);
        if (edges.ContainsKey(key)) return;
        var reverse = new EdgeKey(edge.End, edge.Start);
        if (edges.ContainsKey(reverse))
        {
            edges.Remove(reverse);
            return;
        }
        edges.Add(key, edge);
    }

    private static bool Contains(IReadOnlyList<SourceSegment> segments, Point point,
        DrawingFillRule rule)
    {
        var winding = 0;
        var odd = false;
        foreach (var edge in segments)
        {
            var orientation = Cross(edge.End.X - edge.Start.X, edge.End.Y - edge.Start.Y,
                point.X - edge.Start.X, point.Y - edge.Start.Y);
            if (edge.Start.Y <= point.Y)
            {
                if (edge.End.Y > point.Y && orientation > 0)
                {
                    winding++;
                    odd = !odd;
                }
            }
            else if (edge.End.Y <= point.Y && orientation < 0)
            {
                winding--;
                odd = !odd;
            }
        }
        return rule == DrawingFillRule.EvenOdd ? odd : winding != 0;
    }

    private static List<List<Point>> TraceContours(IReadOnlyList<DirectedEdge> edges, double tolerance)
    {
        var outgoing = new Dictionary<Point, List<int>>();
        for (var i = 0; i < edges.Count; i++)
        {
            if (!outgoing.TryGetValue(edges[i].Start, out var list))
                outgoing.Add(edges[i].Start, list = new List<int>());
            list.Add(i);
        }

        var used = new bool[edges.Count];
        var contours = new List<List<Point>>();
        for (var seed = 0; seed < edges.Count; seed++)
        {
            if (used[seed]) continue;
            var contour = new List<Point>();
            var current = seed;
            var start = edges[current].Start;
            var guard = 0;
            while (true)
            {
                if (used[current])
                    throw new InvalidOperationException("Boolean boundary graph contains a reused edge.");
                used[current] = true;
                var edge = edges[current];
                contour.Add(edge.Start);
                if (edge.End.Equals(start)) break;
                if (!outgoing.TryGetValue(edge.End, out var candidates))
                    throw new InvalidOperationException("Boolean boundary graph could not be closed.");
                current = ChooseNext(edge, candidates, edges, used);
                if (current < 0)
                    throw new InvalidOperationException("Boolean boundary graph could not be closed.");
                if (++guard > edges.Count)
                    throw new InvalidOperationException("Boolean boundary graph contains an invalid cycle.");
            }
            Simplify(contour, tolerance);
            if (contour.Count >= 3 && Math.Abs(SignedArea(contour)) > tolerance * tolerance)
                contours.Add(contour);
        }
        return contours;
    }

    private static int ChooseNext(DirectedEdge incoming, IReadOnlyList<int> candidates,
        IReadOnlyList<DirectedEdge> edges, IReadOnlyList<bool> used)
    {
        var incomingX = incoming.End.X - incoming.Start.X;
        var incomingY = incoming.End.Y - incoming.Start.Y;
        var selected = -1;
        var selectedTurn = double.NegativeInfinity;
        foreach (var candidate in candidates)
        {
            if (used[candidate]) continue;
            var edge = edges[candidate];
            var outgoingX = edge.End.X - edge.Start.X;
            var outgoingY = edge.End.Y - edge.Start.Y;
            var turn = Math.Atan2(Cross(incomingX, incomingY, outgoingX, outgoingY),
                incomingX * outgoingX + incomingY * outgoingY);
            if (turn > selectedTurn)
            {
                selectedTurn = turn;
                selected = candidate;
            }
        }
        return selected;
    }

    private static void Simplify(List<Point> contour, double tolerance)
    {
        var changed = true;
        while (changed && contour.Count >= 3)
        {
            changed = false;
            for (var i = 0; i < contour.Count; i++)
            {
                var previous = contour[(i - 1 + contour.Count) % contour.Count];
                var current = contour[i];
                var next = contour[(i + 1) % contour.Count];
                var firstX = current.X - previous.X;
                var firstY = current.Y - previous.Y;
                var secondX = next.X - current.X;
                var secondY = next.Y - current.Y;
                if (current.Equals(previous) ||
                    Math.Abs(Cross(firstX, firstY, secondX, secondY)) <=
                    tolerance * (Length(firstX, firstY) + Length(secondX, secondY)) &&
                    firstX * secondX + firstY * secondY >= 0)
                {
                    contour.RemoveAt(i);
                    changed = true;
                    break;
                }
            }
        }
    }

    private static void NormalizeContours(List<List<Point>> contours, double tolerance)
    {
        foreach (var contour in contours)
        {
            var first = 0;
            for (var i = 1; i < contour.Count; i++)
            {
                if (contour[i].X < contour[first].X - tolerance ||
                    Math.Abs(contour[i].X - contour[first].X) <= tolerance && contour[i].Y < contour[first].Y)
                    first = i;
            }
            if (first == 0) continue;
            var rotated = new List<Point>(contour.Count);
            for (var i = 0; i < contour.Count; i++) rotated.Add(contour[(first + i) % contour.Count]);
            contour.Clear();
            contour.AddRange(rotated);
        }
        contours.Sort(CompareContours);
    }

    private static int CompareContours(List<Point> first, List<Point> second)
    {
        var comparison = first[0].X.CompareTo(second[0].X);
        if (comparison != 0) return comparison;
        comparison = first[0].Y.CompareTo(second[0].Y);
        if (comparison != 0) return comparison;
        comparison = Math.Abs(SignedArea(second)).CompareTo(Math.Abs(SignedArea(first)));
        if (comparison != 0) return comparison;
        var count = Math.Min(first.Count, second.Count);
        for (var i = 0; i < count; i++)
        {
            comparison = first[i].X.CompareTo(second[i].X);
            if (comparison != 0) return comparison;
            comparison = first[i].Y.CompareTo(second[i].Y);
            if (comparison != 0) return comparison;
        }
        return first.Count.CompareTo(second.Count);
    }

    private static double SignedArea(IReadOnlyList<Point> contour)
    {
        var area = 0d;
        for (var i = 0; i < contour.Count; i++)
        {
            var next = (i + 1) % contour.Count;
            area += contour[i].X * contour[next].Y - contour[next].X * contour[i].Y;
        }
        return area / 2;
    }

    private static bool Evaluate(DrawingPathBooleanOperation operation, bool first, bool other) =>
        operation switch
        {
            DrawingPathBooleanOperation.Union => first || other,
            DrawingPathBooleanOperation.Intersect => first && other,
            DrawingPathBooleanOperation.Difference => first && !other,
            DrawingPathBooleanOperation.Xor => first != other,
            _ => false
        };

    private static Point Snap(Point point, double tolerance) =>
        new(Snap(point.X, tolerance), Snap(point.Y, tolerance));

    private static double Snap(double value, double tolerance)
    {
        var scaled = value / tolerance;
        if (double.IsNaN(scaled) || double.IsInfinity(scaled))
            throw new ArgumentOutOfRangeException(nameof(tolerance),
                "Coordinate cannot be represented on the topology grid.");
        var result = Math.Round(scaled) * tolerance;
        if (double.IsNaN(result) || double.IsInfinity(result))
            throw new ArgumentOutOfRangeException(nameof(tolerance),
                "Coordinate cannot be represented on the topology grid.");
        return result == 0 ? 0 : result;
    }

    private static Point Interpolate(Point start, Point end, double amount)
    {
        if (amount <= 0) return start;
        if (amount >= 1) return end;
        var inverse = 1 - amount;
        return new Point(start.X * inverse + end.X * amount,
            start.Y * inverse + end.Y * amount);
    }

    private static double Cross(double firstX, double firstY, double secondX, double secondY) =>
        firstX * secondY - firstY * secondX;

    private static double Length(double x, double y) => Math.Sqrt(x * x + y * y);
    private static double Clamp01(double value) => value < 0 ? 0 : value > 1 ? 1 : value;
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    private static void ValidateTolerance(double value, string name)
    {
        if (!Finite(value) || value <= 0) throw new ArgumentOutOfRangeException(name);
    }

    private static void ValidateRule(DrawingFillRule rule, string name)
    {
        if (rule != DrawingFillRule.NonZero && rule != DrawingFillRule.EvenOdd)
            throw new ArgumentOutOfRangeException(name);
    }

    private static void ValidateOperation(DrawingPathBooleanOperation operation)
    {
        if (operation < DrawingPathBooleanOperation.Union || operation > DrawingPathBooleanOperation.Xor)
            throw new ArgumentOutOfRangeException(nameof(operation));
    }

    private static InvalidOperationException SegmentBudgetExceeded() => new(
        "Path flattening exceeded the segment budget. Increase maximumSegments or use a larger flatteningTolerance.");

    private sealed class SourceSegment
    {
        internal SourceSegment(Point start, Point end)
        {
            Start = start;
            End = end;
            Cuts = new List<double> { 0, 1 };
        }
        internal Point Start { get; }
        internal Point End { get; }
        internal List<double> Cuts { get; }
    }

    private readonly struct DirectedEdge
    {
        internal DirectedEdge(Point start, Point end) { Start = start; End = end; }
        internal Point Start { get; }
        internal Point End { get; }
    }

    private readonly struct EdgeKey : IEquatable<EdgeKey>
    {
        internal EdgeKey(Point start, Point end) { Start = start; End = end; }
        private Point Start { get; }
        private Point End { get; }
        public bool Equals(EdgeKey other) => Start.Equals(other.Start) && End.Equals(other.End);
        public override bool Equals(object? obj) => obj is EdgeKey other && Equals(other);
        public override int GetHashCode() => (Start, End).GetHashCode();
    }
}
