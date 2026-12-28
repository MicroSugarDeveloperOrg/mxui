using System.Globalization;
using MicroSugar.Mxui.Markup;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Immutable points; replacing the value invalidates geometry once.</summary>
[XamlValue("points")]
public sealed class DrawingPoints
{
    public static DrawingPoints Empty { get; } = new();
    public IReadOnlyList<Point> Values { get; }
    public DrawingPoints(params Point[] points)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));
        if (points.Length > 16384) throw new ArgumentException("Point budget exceeded.", nameof(points));
        var copy = (Point[])points.Clone();
        foreach (var point in copy)
            if (!Finite(point.X) || !Finite(point.Y)) throw new ArgumentOutOfRangeException(nameof(points));
        Values = Array.AsReadOnly(copy);
    }
    public static DrawingPoints Parse(string text)
    {
        var numbers = DrawingShapeValueParser.Numbers(text);
        if (numbers.Length % 2 != 0) throw new FormatException("Points require x,y pairs.");
        var points = new Point[numbers.Length / 2];
        for (var i = 0; i < points.Length; i++) points[i] = new(numbers[2 * i], numbers[2 * i + 1]);
        return new(points);
    }
    private static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v) && Math.Abs(v) <= 1e8;
}

/// <summary>Immutable, positive dash lengths in logical pixels, matching DrawingStrokeStyle.</summary>
[XamlValue("dash-array")]
public sealed class DrawingDashArray
{
    public static DrawingDashArray Empty { get; } = new();
    public IReadOnlyList<double> Values { get; }
    public DrawingDashArray(params double[] values)
    {
        if (values is null) throw new ArgumentNullException(nameof(values));
        if (values.Length > 256) throw new ArgumentException("Dash budget exceeded.", nameof(values));
        var copy = (double[])values.Clone();
        double period = 0;
        foreach (var value in copy)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(values));
            period += value;
        }
        if (double.IsInfinity(period) || copy.Length % 2 != 0 && double.IsInfinity(period * 2))
            throw new ArgumentOutOfRangeException(nameof(values), "Dash period must be finite.");
        Values = Array.AsReadOnly(copy);
    }
    public static DrawingDashArray Parse(string text) => new(DrawingShapeValueParser.Numbers(text));
}

internal static class DrawingShapeValueParser
{
    internal static double[] Numbers(string text)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (text.Length > 1024 * 1024) throw new FormatException("Value text budget exceeded.");
        var parts = text.Split(new[] { ' ', ',', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 32768) throw new FormatException("Value item budget exceeded.");
        var numbers = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]) ||
                double.IsNaN(numbers[i]) || double.IsInfinity(numbers[i])) throw new FormatException("Expected finite invariant numbers.");
        return numbers;
    }
}
