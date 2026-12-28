using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immutable sampled gradient program. Drawing evaluates compiled values, without parsing text or reflecting over business objects.</summary>
public sealed class DrawingSampledGradientBrush : Brush
{
    private readonly DrawingCssPaint _expression;
    private readonly Size _size;
    private readonly Color[] _colors;
    private readonly Func<Point, double, Color> _sample;
    private DrawingImageBrush? _cached;
    private (int Width, int Height) _cacheSize;
    internal DrawingSampledGradientBrush(DrawingCssPaint expression, Size size, Color[] colors, Func<Point, double, Color> sample)
    { _expression = expression; _size = size; _colors = colors; _sample = sample; }
    public Color Sample(Point point) => _sample(point, 0);
    internal DrawingImageBrush Rasterize(Size bounds, Point scale)
    {
        var width = Math.Ceiling(bounds.Width * scale.X); var height = Math.Ceiling(bounds.Height * scale.Y);
        if (!Finite(width) || !Finite(height) || width <= 0 || height <= 0 || width > 8192 || height > 8192 || width * height > 4 * 1024 * 1024)
            throw new InvalidOperationException("CSS gradient raster exceeds the 16 MiB pixel budget.");
        var key = ((int)width, (int)height);
        if (_cached is not null && key == _cacheSize) return _cached;
        var pixels = new byte[checked(key.Item1 * key.Item2 * 4)];
        var footprint = Math.Max(_size.Width / key.Item1, _size.Height / key.Item2);
        using var timing = RenderPerformanceDiagnostics.Begin("CSS.Gradient.Rasterize", nameof(DrawingSampledGradientBrush));
        for (var y = 0; y < key.Item2; y++) for (var x = 0; x < key.Item1; x++)
        {
            var color = _sample(new Point((x + .5) * _size.Width / key.Item1, (y + .5) * _size.Height / key.Item2), footprint);
            var at = (y * key.Item1 + x) * 4; pixels[at] = color.R; pixels[at + 1] = color.G; pixels[at + 2] = color.B; pixels[at + 3] = color.A;
        }
        _cacheSize = key;
        return _cached = new DrawingImageBrush(DrawingImage.FromRgba32(key.Item1, key.Item2, pixels), ImageStretch.Fill);
    }
    protected override bool EqualsCore(Brush other) => ReferenceEquals(this, other) || other is DrawingSampledGradientBrush value &&
        _expression.Equals(value._expression) && _size == value._size && _colors.SequenceEqual(value._colors);
    protected override int GetHashCodeCore() => _expression.GetHashCode() ^ _size.GetHashCode();
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
