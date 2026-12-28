using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>How a geometry outline is stroked (standard Pen): brush, thickness, caps, join and dashes in pixels.</summary>
public sealed class DrawingPen : IEquatable<DrawingPen>
{
    public Brush Brush { get; }
    public DrawingStrokeStyle Style { get; }
    public double Thickness => Style.Width;
    public DrawingPen(Brush brush, double thickness = 1, DrawingLineCap lineCap = DrawingLineCap.Flat, DrawingLineJoin lineJoin = DrawingLineJoin.Miter,
        double miterLimit = 10, double[]? dashArray = null, double dashOffset = 0)
    {
        Brush = brush ?? throw new ArgumentNullException(nameof(brush));
        Style = new DrawingStrokeStyle(thickness, lineCap, lineJoin, dashArray, dashOffset, miterLimit);
    }
    public bool Equals(DrawingPen? other) => other is not null && (ReferenceEquals(this, other) || Brush.Equals(other.Brush) && Style.Width == other.Style.Width &&
        Style.Cap == other.Style.Cap && Style.Join == other.Style.Join && Style.MiterLimit == other.Style.MiterLimit && Style.DashOffset == other.Style.DashOffset &&
        Style.DashPattern.SequenceEqual(other.Style.DashPattern));
    public override bool Equals(object? obj) => obj is DrawingPen pen && Equals(pen);
    public override int GetHashCode() { unchecked { return Brush.GetHashCode() * 31 + Style.Width.GetHashCode(); } }
}

/// <summary>
/// Immutable vector content (standard Drawing): painted straight to an <see cref="IDrawingContext"/> without elements,
/// layout or a scene, so it can serve as brush content (<see cref="DrawingBrush"/>) on every backend.
/// </summary>
public abstract class VectorDrawing
{
    private protected VectorDrawing() { }
    /// <summary>Conservative local bounds of the painted content (strokes included).</summary>
    public abstract Rect Bounds { get; }
    /// <summary>Paints the content in local coordinates.</summary>
    public abstract void Draw(IDrawingContext context);
}

/// <summary>A geometry filled with a brush and / or stroked with a pen (standard GeometryDrawing).</summary>
public sealed class GeometryDrawing : VectorDrawing
{
    public DrawingGeometry Geometry { get; }
    public Brush? Brush { get; }
    public DrawingPen? Pen { get; }
    public GeometryDrawing(IDrawingGeometry geometry, Brush? brush = null, DrawingPen? pen = null)
    { Geometry = DrawingGeometry.Freeze(geometry ?? throw new ArgumentNullException(nameof(geometry))); Brush = brush; Pen = pen; }
    public override Rect Bounds
    {
        get
        {
            if (Geometry.Bounds is not Rect shape) return default;
            if (Pen is null) return shape;
            var half = Pen.Thickness / 2 * (Pen.Style.Join == DrawingLineJoin.Miter ? Math.Max(1, Pen.Style.MiterLimit) : 1);
            return new Rect(shape.X - half, shape.Y - half, shape.Width + 2 * half, shape.Height + 2 * half);
        }
    }
    public override void Draw(IDrawingContext context)
    {
        if (Geometry.Bounds is not Rect shape) return;
        if (Brush is not null) DrawingBrushPainter.FillPath(context, Geometry.Path, shape, Brush, Geometry.FillRule);
        if (Pen is not null) DrawingBrushPainter.StrokePath(context, Geometry.Path, null, Pen.Brush, Pen.Style);
    }
}

/// <summary>An image drawn into a rectangle (standard ImageDrawing).</summary>
public sealed class ImageDrawing : VectorDrawing
{
    public DrawingImage Image { get; }
    public Rect Rect { get; }
    public ImageDrawing(DrawingImage image, Rect rect) { Image = image ?? throw new ArgumentNullException(nameof(image)); Rect = rect; }
    public override Rect Bounds => Rect;
    public override void Draw(IDrawingContext context)
    {
        if (Rect.IsEmpty || context is not IImageDrawingContext images) return;
        images.DrawImage(Image, new Rect(0, 0, Image.PixelWidth, Image.PixelHeight), Rect);
    }
}

/// <summary>Child drawings with a shared transform, opacity and clip (standard DrawingGroup).</summary>
public sealed class DrawingGroup : VectorDrawing
{
    public IReadOnlyList<VectorDrawing> Children { get; }
    public DrawingTransform Transform { get; init; } = DrawingTransform.Identity;
    public double Opacity
    {
        get => _opacity;
        init => _opacity = !double.IsNaN(value) && value >= 0 && value <= 1 ? value : throw new ArgumentOutOfRangeException(nameof(Opacity));
    }
    private readonly double _opacity = 1;
    public DrawingGeometry? ClipGeometry { get; init; }
    public DrawingGroup(params VectorDrawing[] children)
    {
        if (children is null || children.Any(child => child is null)) throw new ArgumentNullException(nameof(children));
        Children = Array.AsReadOnly((VectorDrawing[])children.Clone());
    }
    public override Rect Bounds
    {
        get
        {
            Rect? union = null;
            foreach (var child in Children)
            {
                var bounds = child.Bounds; if (bounds.IsEmpty) continue;
                union = union is { } current ? Union(current, bounds) : bounds;
            }
            if (union is not { } content) return default;
            if (ClipGeometry?.Bounds is Rect clip) content = Intersect(content, clip);
            return Transform.IsIdentity ? content : TransformBounds(Transform, content);
        }
    }
    public override void Draw(IDrawingContext context)
    {
        if (_opacity == 0 || Children.Count == 0) return;
        using var state = context.Save();
        if (!Transform.IsIdentity) context.ConcatTransform(Transform);
        if (ClipGeometry is { } clip)
        {
            if (context is IPathClipDrawingContext paths) paths.ClipPath(clip.Path, clip.FillRule);
            else if (clip.Bounds is Rect box) context.ClipRectangle(box);
        }
        var layer = _opacity == 1 ? null : context is IOpacityLayerDrawingContext layers ? layers.PushOpacity(_opacity) : null;
        try { foreach (var child in Children) child.Draw(context); }
        finally { layer?.Dispose(); }
    }
    private static Rect Union(Rect a, Rect b)
    { var left = Math.Min(a.X, b.X); var top = Math.Min(a.Y, b.Y); return new Rect(left, top, Math.Max(a.Right, b.Right) - left, Math.Max(a.Bottom, b.Bottom) - top); }
    private static Rect Intersect(Rect a, Rect b)
    {
        var left = Math.Max(a.X, b.X); var top = Math.Max(a.Y, b.Y); var right = Math.Min(a.Right, b.Right); var bottom = Math.Min(a.Bottom, b.Bottom);
        return right <= left || bottom <= top ? default : new Rect(left, top, right - left, bottom - top);
    }
    internal static Rect TransformBounds(DrawingTransform transform, Rect rect)
    {
        var a = transform.TransformPoint(new Point(rect.X, rect.Y)); var b = transform.TransformPoint(new Point(rect.Right, rect.Y));
        var c = transform.TransformPoint(new Point(rect.X, rect.Bottom)); var d = transform.TransformPoint(new Point(rect.Right, rect.Bottom));
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)); var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        return new Rect(left, top, Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)) - left, Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)) - top);
    }
}
