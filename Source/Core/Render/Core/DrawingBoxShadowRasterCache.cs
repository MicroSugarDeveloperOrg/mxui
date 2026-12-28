using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Backend-independent box decoration, using the common image and Gaussian kernels.
/// One cache belongs to one border; it retains only the current geometry/style/scale.</summary>
public sealed class DrawingBoxShadowRasterCache
{
    private DrawingBoxShadowCollection? _shadows;
    private Rect _box;
    private CornerRadius _corners;
    private Color _currentColor;
    private Thickness _border;
    private double _scale;
    private long _budget;
    private Layer?[] _layers = Array.Empty<Layer?>();
    internal sealed class Layer(DrawingImage image, Rect bounds) { public DrawingImage Image { get; } = image; public Rect Bounds { get; } = bounds; }

    /// <summary>Bounded scene-owned reuse of immutable decorations across borders and page replacement.
    /// Entries contain geometry, colors and pixels, never controls, scenes or native handles.</summary>
    public sealed class SharedCache
    {
        private sealed class Entry
        {
            internal Rect Box; internal CornerRadius Corners; internal Thickness Border; internal double Scale;
            internal Color Color; internal long Budget, Bytes;
            internal DrawingBoxShadowCollection Shadows = null!;
            internal Layer?[] Layers = null!;
        }
        private readonly LinkedList<Entry> _entries = new();
        private readonly long _capacity;
        private long _bytes;
        public SharedCache(long capacityBytes = 8L * 1024 * 1024)
        { if (capacityBytes <= 0) throw new ArgumentOutOfRangeException(nameof(capacityBytes)); _capacity = capacityBytes; }
        public void Clear() { _entries.Clear(); _bytes = 0; }
        internal bool TryGet(Rect box, CornerRadius corners, Thickness border, DrawingBoxShadowCollection shadows,
            Color color, double scale, long budget, out Layer?[] layers)
        {
            for (var node = _entries.First; node is not null; node = node.Next)
            {
                var e = node.Value;
                if (box != e.Box || !corners.Equals(e.Corners) || border != e.Border || scale != e.Scale ||
                    color != e.Color || budget != e.Budget || !SameShadows(shadows, e.Shadows)) continue;
                _entries.Remove(node); _entries.AddFirst(node); layers = e.Layers; return true;
            }
            layers = Array.Empty<Layer?>(); return false;
        }
        internal void Add(Rect box, CornerRadius corners, Thickness border, DrawingBoxShadowCollection shadows,
            Color color, double scale, long budget, Layer?[] layers, long bytes)
        {
            if (bytes > _capacity || bytes == 0) return;
            while (_entries.Last is { } last && (_bytes + bytes > _capacity || _entries.Count >= 64))
            { _bytes -= last.Value.Bytes; _entries.RemoveLast(); }
            _entries.AddFirst(new Entry { Box = box, Corners = corners, Border = border, Shadows = shadows,
                Color = color, Scale = scale, Budget = budget, Layers = layers, Bytes = bytes });
            _bytes += bytes;
        }
        private static bool SameShadows(DrawingBoxShadowCollection a, DrawingBoxShadowCollection b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++)
            {
                var x = a[i]; var y = b[i];
                if (x.OffsetX != y.OffsetX || x.OffsetY != y.OffsetY || x.BlurRadius != y.BlurRadius ||
                    x.SpreadRadius != y.SpreadRadius || x.Color != y.Color || x.IsInset != y.IsInset) return false;
            }
            return true;
        }
    }

    public static Rect GetInkBounds(Rect box, DrawingBoxShadowCollection shadows, double scale = 1)
    {
        if (scale <= 0 || double.IsInfinity(scale) || double.IsNaN(scale)) throw new ArgumentOutOfRangeException(nameof(scale));
        var left = box.Left; var top = box.Top; var right = box.Right; var bottom = box.Bottom;
        foreach (var s in shadows)
        {
            if (s.IsInset || s.Color is { A: 0 } || box.Width + 2 * s.SpreadRadius <= 0 || box.Height + 2 * s.SpreadRadius <= 0) continue;
            var pad = (Math.Ceiling(s.BlurRadius * scale * 1.5) + 1) / scale;
            left = Math.Min(left, box.Left - s.SpreadRadius + s.OffsetX - pad);
            top = Math.Min(top, box.Top - s.SpreadRadius + s.OffsetY - pad);
            right = Math.Max(right, box.Right + s.SpreadRadius + s.OffsetX + pad);
            bottom = Math.Max(bottom, box.Bottom + s.SpreadRadius + s.OffsetY + pad);
        }
        return new Rect(left, top, right - left, bottom - top);
    }

    public void Draw(IDrawingContext context, Rect box, CornerRadius corners, double borderThickness,
        DrawingBoxShadowCollection shadows, Color currentColor, double scale, long budgetBytes, bool inset)
        => Draw(context, box, corners, new Thickness(borderThickness), shadows, currentColor, scale, budgetBytes, inset, null);

    public void Draw(IDrawingContext context, Rect box, CornerRadius corners, Thickness borderThickness,
        DrawingBoxShadowCollection shadows, Color currentColor, double scale, long budgetBytes, bool inset)
        => Draw(context, box, corners, borderThickness, shadows, currentColor, scale, budgetBytes, inset, null);

    public void Draw(IDrawingContext context, Rect box, CornerRadius corners, double borderThickness,
        DrawingBoxShadowCollection shadows, Color currentColor, double scale, long budgetBytes, bool inset,
        SharedCache? sharedCache)
        => Draw(context, box, corners, new Thickness(borderThickness), shadows, currentColor, scale, budgetBytes, inset, sharedCache);

    public void Draw(IDrawingContext context, Rect box, CornerRadius corners, Thickness borderThickness,
        DrawingBoxShadowCollection shadows, Color currentColor, double scale, long budgetBytes, bool inset,
        SharedCache? sharedCache)
    {
        if (shadows.Count == 0 || box.IsEmpty) return;
        if (context is not IImageDrawingContext images) throw new NotSupportedException("Box shadows require image drawing support.");
        if (scale <= 0 || double.IsInfinity(scale) || double.IsNaN(scale)) throw new ArgumentOutOfRangeException(nameof(scale));
        if (!ReferenceEquals(shadows, _shadows) || box != _box || !corners.Equals(_corners) || borderThickness != _border ||
            currentColor != _currentColor || scale != _scale || budgetBytes != _budget)
        {
            // Publish only after all layers succeeded. A failed allocation does not
            // leave a partly updated decoration or discard the previous valid cache.
            Layer?[] layers;
            if (sharedCache is null || !sharedCache.TryGet(box, corners, borderThickness, shadows, currentColor, scale, budgetBytes, out layers))
            {
                layers = new Layer?[shadows.Count]; long retained = 0;
                for (var i = 0; i < shadows.Count; i++)
                {
                    layers[i] = Create(box, corners, borderThickness, shadows[i], shadows[i].Color ?? currentColor, scale, budgetBytes - retained);
                    if (layers[i] is { } layer) retained = checked(retained + (long)layer.Image.PixelWidth * layer.Image.PixelHeight * 4);
                }
                sharedCache?.Add(box, corners, borderThickness, shadows, currentColor, scale, budgetBytes, layers, retained);
            }
            _layers = layers; _shadows = shadows; _box = box; _corners = corners; _border = borderThickness;
            _currentColor = currentColor; _scale = scale; _budget = budgetBytes;
        }
        for (var i = _layers.Length - 1; i >= 0; i--)
            if (shadows[i].IsInset == inset && _layers[i] is { } layer)
                images.DrawImage(layer.Image, new Rect(0, 0, layer.Image.PixelWidth, layer.Image.PixelHeight), layer.Bounds);
    }

    private static Layer? Create(Rect box, CornerRadius corners, Thickness border, DrawingBoxShadow shadow, Color color, double scale, long budget)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Effects.BoxShadow.Create", nameof(DrawingBoxShadowRasterCache));
        if (color.A == 0) return null;
        var outer = new Shape(box, corners);
        var edge = shadow.IsInset ? outer.Inset(border) : outer;
        if (edge.Bounds.IsEmpty) return null;
        var spread = shadow.IsInset ? -shadow.SpreadRadius : shadow.SpreadRadius;
        var shape = edge.Spread(spread, !shadow.IsInset).Offset(shadow.OffsetX, shadow.OffsetY);
        if (!shadow.IsInset && shape.Bounds.IsEmpty) return null;
        var sigma = shadow.BlurRadius * scale / 2;
        if (sigma > DrawingRasterEffects.MaximumSigmaPixels) throw new InvalidOperationException("Box shadow blur exceeds the raster kernel limit.");
        var padding = Math.Ceiling(sigma * 3) + 1;
        var source = shadow.IsInset ? Inflate(edge.Bounds, padding / scale) : shape.Bounds;
        var x0 = Math.Floor(source.Left * scale); var y0 = Math.Floor(source.Top * scale);
        var x1 = Math.Ceiling(source.Right * scale); var y1 = Math.Ceiling(source.Bottom * scale);
        var width = Dimension(x1 - x0); var height = Dimension(y1 - y0);
        var filteredWidth = width + 2 * Math.Ceiling(sigma * 3);
        var filteredHeight = height + 2 * Math.Ceiling(sigma * 3);
        // Include the shared blur's intermediates and both source/final images.
        if (budget <= 0 || filteredWidth * filteredHeight * 4 * 12 > budget || filteredWidth * filteredHeight * 4 > int.MaxValue)
            throw new InvalidOperationException("Box shadow exceeds the drawing layer budget.");
        var pixels = new byte[checked(width * height)];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var coverage = Coverage(shape, (x0 + x) / scale, (y0 + y) / scale, 1 / scale);
            pixels[y * width + x] = (byte)Math.Round(255 * (shadow.IsInset ? 1 - coverage : coverage));
        }
        var blurred = DrawingRasterEffects.BlurAlphaMask(pixels, width, height, sigma, budget);
        x0 -= blurred.Radius; y0 -= blurred.Radius;
        var blurredPixels = blurred.Pixels;
        var left = shadow.IsInset ? Math.Max(0, (int)(Math.Floor(edge.Bounds.Left * scale) - x0)) : 0;
        var top = shadow.IsInset ? Math.Max(0, (int)(Math.Floor(edge.Bounds.Top * scale) - y0)) : 0;
        var right = shadow.IsInset ? Math.Min(blurred.Width, (int)(Math.Ceiling(edge.Bounds.Right * scale) - x0)) : blurred.Width;
        var bottom = shadow.IsInset ? Math.Min(blurred.Height, (int)(Math.Ceiling(edge.Bounds.Bottom * scale) - y0)) : blurred.Height;
        width = right - left; height = bottom - top;
        if (width <= 0 || height <= 0) return null;
        var output = new byte[checked(width * height * 4)];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var clip = Coverage(edge, (x0 + left + x) / scale, (y0 + top + y) / scale, 1 / scale);
            var a = blurredPixels[(y + top) * blurred.Width + x + left];
            var i = (y * width + x) * 4;
            output[i] = color.R; output[i + 1] = color.G; output[i + 2] = color.B;
            output[i + 3] = (byte)Math.Round(a * color.A / 255d * (shadow.IsInset ? clip : 1 - clip));
        }
        return new Layer(DrawingImage.FromOwnedRgba32(width, height, output), new Rect((x0 + left) / scale, (y0 + top) / scale, width / scale, height / scale));
    }
    private static int Dimension(double value)
        => value >= 1 && value <= int.MaxValue ? (int)value : throw new InvalidOperationException("Box shadow dimensions are not representable.");
    private static Rect Inflate(Rect rect, double spread) => new(rect.X - spread, rect.Y - spread, Math.Max(0, rect.Width + 2 * spread), Math.Max(0, rect.Height + 2 * spread));
    private static double Coverage(Shape shape, double x, double y, double pixel)
    {
        if (shape.OutsidePixel(x, y, pixel)) return 0;
        if (shape.InteriorPixel(x, y, pixel)) return 1;
        // Subpixel coverage keeps hard (zero blur) rounded shadows smooth as well.
        var n = 0;
        for (var iy = 0; iy < 4; iy++) for (var ix = 0; ix < 4; ix++)
            if (shape.Contains(x + (ix + .5) * pixel / 4, y + (iy + .5) * pixel / 4)) n++;
        return n / 16d;
    }
    private readonly struct Shape
    {
        public Rect Bounds { get; }
        private readonly CornerRadius _r;
        private readonly double _left, _top, _right, _bottom;
        public Shape(Rect bounds, CornerRadius radii)
        {
            var tl = radii.TopLeft > 0 && radii.TopLeftY > 0; var tr = radii.TopRight > 0 && radii.TopRightY > 0;
            var br = radii.BottomRight > 0 && radii.BottomRightY > 0; var bl = radii.BottomLeft > 0 && radii.BottomLeftY > 0;
            radii = new CornerRadius(tl ? radii.TopLeft : 0, tr ? radii.TopRight : 0, br ? radii.BottomRight : 0, bl ? radii.BottomLeft : 0,
                tl ? radii.TopLeftY : 0, tr ? radii.TopRightY : 0, br ? radii.BottomRightY : 0, bl ? radii.BottomLeftY : 0);
            Bounds = bounds;
            _left = bounds.Left; _top = bounds.Top; _right = bounds.Right; _bottom = bounds.Bottom;
            var factor = 1d;
            void Fit(double extent, double sum) { if (sum > 0) factor = Math.Min(factor, extent / sum); }
            Fit(bounds.Width, radii.TopLeft + radii.TopRight); Fit(bounds.Width, radii.BottomLeft + radii.BottomRight);
            Fit(bounds.Height, radii.TopLeftY + radii.BottomLeftY); Fit(bounds.Height, radii.TopRightY + radii.BottomRightY);
            _r = radii.Scale(factor);
        }
        public Shape Inset(Thickness border)
        {
            if (border.IsUniform) return Spread(-Math.Min(Math.Max(0, border.Left), Math.Min(Bounds.Width, Bounds.Height) / 2), false);
            var clamped = new Thickness(
                Math.Min(Math.Max(0, border.Left), Bounds.Width / 2),
                Math.Min(Math.Max(0, border.Top), Bounds.Height / 2),
                Math.Min(Math.Max(0, border.Right), Math.Max(0, Bounds.Width - Math.Min(Math.Max(0, border.Left), Bounds.Width / 2))),
                Math.Min(Math.Max(0, border.Bottom), Math.Max(0, Bounds.Height - Math.Min(Math.Max(0, border.Top), Bounds.Height / 2))));
            return new(new Rect(Bounds.X + clamped.Left, Bounds.Y + clamped.Top,
                Math.Max(0, Bounds.Width - clamped.Horizontal), Math.Max(0, Bounds.Height - clamped.Vertical)),
                _r.Deflate(clamped));
        }
        public bool OutsidePixel(double x, double y, double pixel) => Bounds.IsEmpty || x + pixel <= _left || x >= _right || y + pixel <= _top || y >= _bottom;
        public bool InteriorPixel(double x, double y, double pixel) =>
            x >= _left && x + pixel <= _right && y >= _top && y + pixel <= _bottom &&
            (x >= _left + _r.TopLeft || y >= _top + _r.TopLeftY) &&
            (x + pixel <= _right - _r.TopRight || y >= _top + _r.TopRightY) &&
            (x + pixel <= _right - _r.BottomRight || y + pixel <= _bottom - _r.BottomRightY) &&
            (x >= _left + _r.BottomLeft || y + pixel <= _bottom - _r.BottomLeftY);
        public Shape Offset(double x, double y) => new(new Rect(Bounds.X + x, Bounds.Y + y, Bounds.Width, Bounds.Height), _r);
        public Shape Spread(double spread, bool outer)
        {
            double Radius(double r) => Math.Max(0, r + (outer && spread > 0 && r < spread ? spread * (1 - Math.Pow(1 - r / spread, 3)) : spread));
            return new Shape(Inflate(Bounds, spread), new CornerRadius(Radius(_r.TopLeft), Radius(_r.TopRight), Radius(_r.BottomRight), Radius(_r.BottomLeft), Radius(_r.TopLeftY), Radius(_r.TopRightY), Radius(_r.BottomRightY), Radius(_r.BottomLeftY)));
        }
        public bool Contains(double x, double y)
        {
            if (Bounds.IsEmpty || x < _left || x >= _right || y < _top || y >= _bottom) return false;
            bool Corner(double cx, double cy, double rx, double ry) => rx <= 0 || ry <= 0 || (rx == ry ? (x-cx)*(x-cx) + (y-cy)*(y-cy) <= rx*rx : (x-cx)*(x-cx)/(rx*rx) + (y-cy)*(y-cy)/(ry*ry) <= 1);
            if (x < _left + _r.TopLeft && y < _top + _r.TopLeftY) return Corner(_left + _r.TopLeft, _top + _r.TopLeftY, _r.TopLeft, _r.TopLeftY);
            if (x > _right - _r.TopRight && y < _top + _r.TopRightY) return Corner(_right - _r.TopRight, _top + _r.TopRightY, _r.TopRight, _r.TopRightY);
            if (x > _right - _r.BottomRight && y > _bottom - _r.BottomRightY) return Corner(_right - _r.BottomRight, _bottom - _r.BottomRightY, _r.BottomRight, _r.BottomRightY);
            if (x < _left + _r.BottomLeft && y > _bottom - _r.BottomLeftY) return Corner(_left + _r.BottomLeft, _bottom - _r.BottomLeftY, _r.BottomLeft, _r.BottomLeftY);
            return true;
        }
    }
}
