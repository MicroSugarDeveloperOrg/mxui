namespace MicroSugar.Mxui.Media;

/// <summary>
/// Standard GradientSpreadMethod for backends whose gradients only pad: a Reflect or Repeat brush becomes an equivalent Pad
/// brush for one fill box, its axis (or radii) extended to cover the box and its stops repeated per period. Pad brushes
/// and degenerate geometry are returned unchanged, so callers can apply it unconditionally where a brush meets its bounds.
/// </summary>
public static class GradientSpread
{
    /// <summary>Upper bound of repeated periods; finer stripes than this are far below a pixel at any real size.</summary>
    public const int MaxPeriods = 1024;

    public static Brush Normalize(Brush brush, Size box) => brush switch
    {
        LinearGradientBrush { SpreadMethod: not GradientSpreadMethod.Pad } linear => Normalize(linear, box),
        RadialGradientBrush { SpreadMethod: not GradientSpreadMethod.Pad } radial => Normalize(radial, box),
        _ => brush
    };

    public static LinearGradientBrush Normalize(LinearGradientBrush brush, Size box)
    {
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (brush.SpreadMethod == GradientSpreadMethod.Pad || !Usable(box)) return brush;
        double sx = brush.StartPoint.X * box.Width, sy = brush.StartPoint.Y * box.Height;
        double dx = brush.EndPoint.X * box.Width - sx, dy = brush.EndPoint.Y * box.Height - sy;
        var length = dx * dx + dy * dy;
        if (!(length > 0)) return brush;
        double min = 0, max = 1;
        foreach (var (x, y) in new[] { (0d, 0d), (box.Width, 0d), (0d, box.Height), (box.Width, box.Height) })
        {
            var t = ((x - sx) * dx + (y - sy) * dy) / length;
            min = Math.Min(min, t); max = Math.Max(max, t);
        }
        var (first, last) = Periods(Math.Floor(min), Math.Ceiling(max));
        return new LinearGradientBrush(
            new Point((sx + first * dx) / box.Width, (sy + first * dy) / box.Height),
            new Point((sx + last * dx) / box.Width, (sy + last * dy) / box.Height),
            Stops(brush.GradientStops, first, last, brush.SpreadMethod == GradientSpreadMethod.Reflect));
    }

    public static RadialGradientBrush Normalize(RadialGradientBrush brush, Size box)
    {
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (brush.SpreadMethod == GradientSpreadMethod.Pad || !Usable(box)) return brush;
        double rx = brush.RadiusX * box.Width, ry = brush.RadiusY * box.Height;
        if (!(rx > 0) || !(ry > 0)) return brush;
        // Unit-circle space of the end ellipse. The circle at parameter t has centre O + t(C - O) and radius t, so a point P
        // satisfies t <= |P - O| / (1 - |C - O|) while the focus lies inside the ellipse.
        double ox = brush.Origin.X * box.Width / rx, oy = brush.Origin.Y * box.Height / ry;
        double fx = brush.Center.X * box.Width / rx - ox, fy = brush.Center.Y * box.Height / ry - oy;
        var focus = Math.Sqrt(fx * fx + fy * fy);
        if (!(focus < 1)) return brush;
        double reach = 1;
        foreach (var (x, y) in new[] { (0d, 0d), (box.Width, 0d), (0d, box.Height), (box.Width, box.Height) })
        {
            double px = x / rx - ox, py = y / ry - oy;
            reach = Math.Max(reach, Math.Sqrt(px * px + py * py) / (1 - focus));
        }
        var (_, periods) = Periods(0, Math.Ceiling(reach));
        var center = new Point(brush.Origin.X + periods * (brush.Center.X - brush.Origin.X), brush.Origin.Y + periods * (brush.Center.Y - brush.Origin.Y));
        return new RadialGradientBrush(center, brush.RadiusX * periods, brush.RadiusY * periods, brush.Origin,
            Stops(brush.GradientStops, 0, periods, brush.SpreadMethod == GradientSpreadMethod.Reflect));
    }

    /// <summary>
    /// For native layers that keep relative coordinates while their box resizes (CAGradientLayer): an expansion valid at
    /// every aspect ratio. Radial geometry is already size-independent in relative units; a linear brush covers the
    /// parameter range of both pure-axis cases, since at any aspect t lies between them.
    /// </summary>
    public static Brush NormalizeForAnySize(Brush brush) => brush switch
    {
        LinearGradientBrush { SpreadMethod: not GradientSpreadMethod.Pad } linear => NormalizeForAnySize(linear),
        RadialGradientBrush { SpreadMethod: not GradientSpreadMethod.Pad } radial => Normalize(radial, new Size(1, 1)),
        _ => brush
    };

    public static LinearGradientBrush NormalizeForAnySize(LinearGradientBrush brush)
    {
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (brush.SpreadMethod == GradientSpreadMethod.Pad) return brush;
        double sx = brush.StartPoint.X, sy = brush.StartPoint.Y, dx = brush.EndPoint.X - sx, dy = brush.EndPoint.Y - sy;
        double min = 0, max = 1;
        foreach (var (x, y) in new[] { (0d, 0d), (1d, 0d), (0d, 1d), (1d, 1d) })
        {
            if (dx != 0) { var a = (x - sx) / dx; min = Math.Min(min, a); max = Math.Max(max, a); }
            if (dy != 0) { var b = (y - sy) / dy; min = Math.Min(min, b); max = Math.Max(max, b); }
        }
        var (first, last) = Periods(Math.Floor(min), Math.Ceiling(max));
        return new LinearGradientBrush(new Point(sx + first * dx, sy + first * dy), new Point(sx + last * dx, sy + last * dy),
            Stops(brush.GradientStops, first, last, brush.SpreadMethod == GradientSpreadMethod.Reflect));
    }

    /// <summary>Gradient parameter t mapped into [0, 1] by a spread method (for samplers and shaders).</summary>
    public static double Map(double t, GradientSpreadMethod method) => method switch
    {
        GradientSpreadMethod.Repeat => t - Math.Floor(t),
        GradientSpreadMethod.Reflect => 1 - Math.Abs(t - 2 * Math.Floor(t / 2) - 1),
        _ => t < 0 ? 0 : t > 1 ? 1 : t
    };

    private static bool Usable(Size box) => box.Width > 0 && box.Height > 0 && !double.IsInfinity(box.Width) && !double.IsInfinity(box.Height);

    private static (int First, int Last) Periods(double first, double last)
    {
        // Keep the periods nearest the defined gradient when the box would need more than the cap.
        var a = (int)Math.Max(first, -MaxPeriods); var b = (int)Math.Min(last, MaxPeriods);
        if (b - a > MaxPeriods) { a = Math.Max(a, -MaxPeriods / 2); b = Math.Min(b, a + MaxPeriods); }
        return (a, Math.Max(b, a + 1));
    }

    private static GradientStop[] Stops(IReadOnlyList<GradientStop> stops, int first, int last, bool reflect)
    {
        // One period from 0 to 1, padded with its end colours where the stops do not reach the ends.
        var period = new List<GradientStop>(stops.Count + 2);
        if (stops[0].Offset > 0) period.Add(new GradientStop(0, stops[0].Color));
        period.AddRange(stops);
        if (stops[stops.Count - 1].Offset < 1) period.Add(new GradientStop(1, stops[stops.Count - 1].Color));
        var count = last - first;
        var result = new GradientStop[period.Count * count];
        var index = 0;
        for (var k = first; k < last; k++)
        {
            var mirrored = reflect && (k % 2 + 2) % 2 == 1;
            for (var i = 0; i < period.Count; i++)
            {
                var stop = mirrored ? period[period.Count - 1 - i] : period[i];
                var offset = (k - first + (mirrored ? 1 - stop.Offset : stop.Offset)) / count;
                result[index++] = new GradientStop(Math.Min(1, Math.Max(0, offset)), stop.Color);
            }
        }
        return result;
    }
}
