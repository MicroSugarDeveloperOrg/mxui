using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Resolved source and destination rectangles for one non-tiled image-brush fill.</summary>
public readonly struct DrawingImageBrushProjection
{
    private const int MaximumTileCount = 65536;

    private DrawingImageBrushProjection(Rect source, Rect destination, Rect bounds, bool isEmpty)
    {
        Source = source;
        Destination = destination;
        Bounds = bounds;
        IsEmpty = isEmpty;
    }

    /// <summary>Physical-pixel source region.</summary>
    public Rect Source { get; }

    /// <summary>Absolute logical destination rectangle; it may extend outside <see cref="Bounds"/>.</summary>
    public Rect Destination { get; }

    /// <summary>The local brush box supplied by the drawing caller.</summary>
    public Rect Bounds { get; }

    /// <summary>True only when the target bounds have zero width or height.</summary>
    public bool IsEmpty { get; }

    /// <summary>
    /// Enumerates every full tile that intersects the brush bounds. Destinations are deliberately
    /// not cropped: the backend clips them to the brush bounds and then to the rectangle or path
    /// before drawing. Mirror flags reverse sampling without encoding negative source dimensions.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="brush"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> is invalid or its tile indices cannot be represented.</exception>
    /// <exception cref="InvalidOperationException">The projection would exceed 65,536 tiles.</exception>
    public static IEnumerable<DrawingImageBrushTile> EnumerateTiles(DrawingImageBrush brush, Rect bounds)
    {
        var projection = Project(brush, bounds);
        if (projection.IsEmpty) return Array.Empty<DrawingImageBrushTile>();

        var firstX = FirstIndex(brush.TileModeX, bounds.X, projection.Destination.X, projection.Destination.Width);
        var lastX = LastIndex(brush.TileModeX, bounds.Right, projection.Destination.X, projection.Destination.Width);
        var firstY = FirstIndex(brush.TileModeY, bounds.Y, projection.Destination.Y, projection.Destination.Height);
        var lastY = LastIndex(brush.TileModeY, bounds.Bottom, projection.Destination.Y, projection.Destination.Height);
        ValidateTileCount(firstX, lastX, firstY, lastY);

        return EnumerateValidated(brush, projection, firstX, lastX, firstY, lastY);
    }

    private static IEnumerable<DrawingImageBrushTile> EnumerateValidated(
        DrawingImageBrush brush,
        DrawingImageBrushProjection projection,
        int firstX,
        int lastX,
        int firstY,
        int lastY)
    {
        for (var y = firstY; ; y++)
        {
            for (var x = firstX; ; x++)
            {
                yield return new DrawingImageBrushTile(
                    projection.Source,
                    new Rect(
                        projection.Destination.X + x * projection.Destination.Width,
                        projection.Destination.Y + y * projection.Destination.Height,
                        projection.Destination.Width,
                        projection.Destination.Height),
                    brush.TileModeX == DrawingImageTileMode.Mirror && IsOdd(x),
                    brush.TileModeY == DrawingImageTileMode.Mirror && IsOdd(y));
                if (x == lastX) break;
            }
            if (y == lastY) break;
        }
    }

    /// <summary>Resolves the centered base tile for a brush and logical bounds.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="brush"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> or the derived destination is outside the supported numeric range.</exception>
    public static DrawingImageBrushProjection Project(DrawingImageBrush brush, Rect bounds)
    {
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        ValidateBounds(bounds);
        if (bounds.IsEmpty)
            return new DrawingImageBrushProjection(brush.Source, Rect.Zero, bounds, true);

        var sourceWidth = brush.Source.Width;
        var sourceHeight = brush.Source.Height;
        double width;
        double height;

        switch (brush.Stretch)
        {
            case ImageStretch.None:
                width = sourceWidth;
                height = sourceHeight;
                break;
            case ImageStretch.Fill:
                width = bounds.Width;
                height = bounds.Height;
                break;
            case ImageStretch.Uniform:
                var contain = Math.Min(bounds.Width / sourceWidth, bounds.Height / sourceHeight);
                width = sourceWidth * contain;
                height = sourceHeight * contain;
                break;
            case ImageStretch.UniformToFill:
                var cover = Math.Max(bounds.Width / sourceWidth, bounds.Height / sourceHeight);
                width = sourceWidth * cover;
                height = sourceHeight * cover;
                break;
            default:
                throw new InvalidOperationException("The image brush contains an invalid stretch mode.");
        }

        var destination = new Rect(
            bounds.X + (bounds.Width - width) / 2d,
            bounds.Y + (bounds.Height - height) / 2d,
            width,
            height);
        if (!IsFinite(destination.X) || !IsFinite(destination.Y) ||
            !IsFinite(destination.Width) || !IsFinite(destination.Height) ||
            !IsFinite(destination.Right) || !IsFinite(destination.Bottom))
            throw new ArgumentOutOfRangeException(nameof(bounds),
                "The projected image-brush destination is outside the supported numeric range.");
        return new DrawingImageBrushProjection(brush.Source, destination, bounds, false);
    }

    private static void ValidateBounds(Rect bounds)
    {
        if (bounds.Width < 0 || bounds.Height < 0 ||
            !IsFinite(bounds.X) || !IsFinite(bounds.Y) ||
            !IsFinite(bounds.Width) || !IsFinite(bounds.Height) ||
            !IsFinite(bounds.Right) || !IsFinite(bounds.Bottom))
            throw new ArgumentOutOfRangeException(nameof(bounds));
    }

    private static int FirstIndex(DrawingImageTileMode mode, double boundsStart, double tileStart, double tileLength)
    {
        if (mode == DrawingImageTileMode.None) return 0;
        return CheckedIndex(Math.Floor((boundsStart - tileStart) / tileLength));
    }

    private static int LastIndex(DrawingImageTileMode mode, double boundsEnd, double tileStart, double tileLength)
    {
        if (mode == DrawingImageTileMode.None) return 0;
        return CheckedIndex(Math.Ceiling((boundsEnd - tileStart) / tileLength) - 1d);
    }

    private static int CheckedIndex(double value)
    {
        if (!IsFinite(value) || value < int.MinValue || value > int.MaxValue)
            throw new ArgumentOutOfRangeException("bounds", "The requested tile range is too large.");
        return (int)value;
    }

    private static void ValidateTileCount(int firstX, int lastX, int firstY, int lastY)
    {
        var countX = (long)lastX - firstX + 1;
        var countY = (long)lastY - firstY + 1;
        if (countX > MaximumTileCount || countY > MaximumTileCount ||
            countX > MaximumTileCount / countY)
            throw new InvalidOperationException(
                $"Image-brush projection exceeded the {MaximumTileCount} tile limit.");
    }

    private static bool IsOdd(int value) => (value & 1) != 0;

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
