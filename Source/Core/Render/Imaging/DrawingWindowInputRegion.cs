namespace MicroSugar.Mxui.Rendering;

/// <summary>Build input geometry from existing assets, without reading rendered GPU frames.</summary>
public static class DrawingWindowInputRegion
{
    public static WindowInputRegion FromImage(DrawingImage image, byte alphaThreshold = 0)
    {
        if (image is null) throw new ArgumentNullException(nameof(image));
        var pixels = image.PixelsForReadOnlyUse;
        return Create(image.PixelWidth, image.PixelHeight, (x, y) => pixels[(y * image.PixelWidth + x) * 4 + 3] > alphaThreshold);
    }
    public static WindowInputRegion FromGeometry(DrawingGeometry geometry, int width = 360, int height = 300)
    {
        if (geometry is null) throw new ArgumentNullException(nameof(geometry));
        if (geometry.Bounds is not { } bounds || bounds.Width <= 0 || bounds.Height <= 0) return new WindowInputRegion();
        var snapshot = geometry.Path.CreateGeometrySnapshot();
        return Create(width, height, (x, y) => snapshot.FillContains(
            new Point(bounds.X + (x + .5) / width * bounds.Width, bounds.Y + (y + .5) / height * bounds.Height), geometry.FillRule));
    }
    private static WindowInputRegion Create(int width, int height, Func<int, int, bool> contains) => Sample(width, height, contains);
    /// <summary>Bounded retained-geometry sampling for native input masks; not image rendering.</summary>
    public static WindowInputRegion Sample(int width, int height, Func<int, int, bool> contains)
    {
        if (width <= 0 || height <= 0 || (long)width * height > 16_777_216) throw new ArgumentOutOfRangeException(nameof(width));
        var rectangles = new List<Rect>();
        var previous = new Dictionary<(int Left, int Right), int>();
        for (var y = 0; y < height; y++)
        {
            var current = new Dictionary<(int Left, int Right), int>();
            for (var x = 0; x < width;)
            {
                if (!contains(x, y)) { x++; continue; }
                var left = x++;
                while (x < width && contains(x, y)) x++;
                var span = (left, x);
                if (previous.TryGetValue(span, out var index))
                { var r = rectangles[index]; rectangles[index] = new Rect(r.X, r.Y, r.Width, r.Height + 1d / height); }
                else
                {
                    if (rectangles.Count >= 65536) throw new InvalidOperationException("Input region exceeds the native rectangle budget.");
                    index = rectangles.Count;
                    rectangles.Add(new Rect((double)left / width, (double)y / height, (double)(x - left) / width, 1d / height));
                }
                current.Add(span, index);
            }
            previous = current;
        }
        return new WindowInputRegion(rectangles.Select(r => (WindowShapePrimitive)new WindowShapeRectangle(r)).ToArray());
    }
}
