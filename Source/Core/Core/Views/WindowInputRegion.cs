namespace MicroSugar.Mxui;

/// <summary>Immutable, normalized client-area input geometry. Null on Window means
/// default input; an empty instance means no client-area input. It never changes rendering.</summary>
public sealed class WindowInputRegion
{
    public IReadOnlyList<WindowShapePrimitive> Primitives { get; }
    public WindowInputRegion(params WindowShapePrimitive[] primitives)
    {
        if (primitives is null) throw new ArgumentNullException(nameof(primitives));
        Primitives = primitives.Length == 0 ? Array.Empty<WindowShapePrimitive>() : new WindowShape(primitives).Primitives;
    }
    public bool Contains(Point point)
    {
        if (point.X < 0 || point.Y < 0 || point.X >= 1 || point.Y >= 1) return false;
        return Intervals(point.Y).Any(span => point.X >= span.Left && point.X < span.Right);
    }
    // Pixel-center sampling is for native input regions only, never frame rasterization.
    public IReadOnlyList<Rect> GetRectangles(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > 65536 || height > 65536) throw new ArgumentOutOfRangeException(nameof(width));
        var result = new List<Rect>();
        var previous = new List<int>();
        for (var y = 0; y < height; y++)
        {
            var spans = Intervals((y + .5) / height).Select(span => (
                Left: (int)Math.Ceiling(Math.Max(0, Math.Min(1, span.Left)) * width - .5),
                Right: (int)Math.Ceiling(Math.Max(0, Math.Min(1, span.Right)) * width - .5)))
                .Where(span => span.Right > span.Left).OrderBy(span => span.Left).ToArray();
            var merged = new List<(int Left, int Right)>();
            foreach (var span in spans)
            {
                if (merged.Count > 0 && span.Left <= merged[merged.Count - 1].Right)
                { var last = merged[merged.Count - 1]; merged[merged.Count - 1] = (last.Left, Math.Max(last.Right, span.Right)); }
                else merged.Add(span);
            }
            var current = new List<int>();
            foreach (var span in merged)
            {
                var match = previous.FindIndex(i => result[i].X == span.Left && result[i].Width == span.Right - span.Left);
                var index = match < 0 ? result.Count : previous[match];
                if (match >= 0)
                { var r = result[index]; result[index] = new Rect(r.X, r.Y, r.Width, r.Height + 1); }
                else { index = result.Count; result.Add(new Rect(span.Left, y, span.Right - span.Left, 1)); }
                current.Add(index);
            }
            previous = current;
        }
        return result.AsReadOnly();
    }
    private IEnumerable<(double Left, double Right)> Intervals(double y)
    {
        foreach (var primitive in Primitives)
        {
            if (primitive is WindowShapeRectangle rectangle)
            {
                var b = rectangle.Bounds;
                if (y >= b.Y && y < b.Bottom) yield return (b.X, b.Right);
            }
            else if (primitive is WindowShapeEllipse ellipse)
            {
                var dy = (y - ellipse.Center.Y) / ellipse.RadiusY;
                if (Math.Abs(dy) >= 1) continue;
                var dx = ellipse.RadiusX * Math.Sqrt(1 - dy * dy);
                yield return (ellipse.Center.X - dx, ellipse.Center.X + dx);
            }
            else if (primitive is WindowShapePolygon polygon)
            {
                var crossings = new List<(double X, int Winding)>();
                for (var i = 0; i < polygon.Points.Count; i++)
                {
                    var a = polygon.Points[i]; var b = polygon.Points[(i + 1) % polygon.Points.Count];
                    if ((a.Y <= y && b.Y > y) || (b.Y <= y && a.Y > y))
                        crossings.Add((a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X), b.Y > a.Y ? 1 : -1));
                }
                crossings.Sort((a, b) => a.X.CompareTo(b.X));
                var winding = 0; var left = 0d;
                foreach (var crossing in crossings)
                {
                    var before = winding; winding += crossing.Winding;
                    if (before == 0 && winding != 0) left = crossing.X;
                    else if (before != 0 && winding == 0) yield return (left, crossing.X);
                }
            }
        }
    }
}
