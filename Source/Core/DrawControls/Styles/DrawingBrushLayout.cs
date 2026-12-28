using System.Collections;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public readonly record struct DrawingBrushPosition(DrawingLength X, DrawingLength Y);
public enum DrawingBrushBox { BorderBox, PaddingBox, ContentBox }
public enum DrawingBrushSizeMode { Explicit, Cover, Contain }
public readonly record struct DrawingBrushSize(DrawingLength? Width, DrawingLength? Height,
    DrawingBrushSizeMode Mode = DrawingBrushSizeMode.Explicit);
public enum DrawingBrushRepeatMode { Repeat, NoRepeat, Space, Round }
public readonly record struct DrawingBrushRepeat(DrawingBrushRepeatMode X, DrawingBrushRepeatMode Y);

/// <summary>Immutable brush parameter list; shorter lists cycle across paint layers.</summary>
public sealed class DrawingBrushList<T> : IReadOnlyList<T>, IEquatable<DrawingBrushList<T>>
{
    private readonly T[] _items;
    public DrawingBrushList(params T[] items)
    {
        if (items is null || items.Length is < 1 or > 16) throw new ArgumentException("A brush parameter list requires 1 to 16 items.", nameof(items));
        _items = (T[])items.Clone();
    }
    private DrawingBrushList(T[] items, bool computed) => _items = items;
    internal static DrawingBrushList<T> Computed(T[] items) => items.Length is >= 1 and <= 240
        ? new(items, true) : throw new ArgumentException("A computed brush list exceeds its 240-item budget.", nameof(items));
    public int Count => _items.Length;
    public T this[int index] => _items[index];
    internal T Cycle(int index) => _items[index % Count];
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_items).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public bool Equals(DrawingBrushList<T>? other) => other is not null && _items.SequenceEqual(other._items);
    public override bool Equals(object? other) => other is DrawingBrushList<T> list && Equals(list);
    public override int GetHashCode() => _items.Aggregate(17, (hash, item) => unchecked(hash * 31 + (item is null ? 0 : item.GetHashCode())));
}

/// <summary>Build-time coefficients for independently cascading background lengths.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssBackgroundLengths : IBindableValueDeclaration, IDrawingCssContextValue, IDrawingCssInputs
{
    private readonly DrawingBrushList<DrawingBrushPosition>? _positions;
    private readonly DrawingBrushList<DrawingBrushSize>? _sizes;
    public DrawingCssBackgroundLengths(DrawingBrushList<DrawingBrushPosition> positions) => _positions = positions;
    public DrawingCssBackgroundLengths(DrawingBrushList<DrawingBrushSize> sizes) => _sizes = sizes;
    IEnumerable<object> IDrawingCssInputs.CssInputs=>(_positions?.SelectMany(p=>new[]{p.X,p.Y})??_sizes!.SelectMany(s=>new[]{s.Width??default,s.Height??default})).SelectMany(length=>length.Expression?.Inputs??[]);
    public object Resolve(DrawingElement target, BindableProperty property)
    {
        var font = target.FontSize; var root = DrawingFontMetrics.RootFontSize(target, false);
        return _positions is not null
            ? DrawingBrushList<DrawingBrushPosition>.Computed(_positions.Select(p => new DrawingBrushPosition(p.X.WithContext(target), p.Y.WithContext(target))).ToArray())
            : DrawingBrushList<DrawingBrushSize>.Computed(_sizes!.Select(s => new DrawingBrushSize(s.Width?.WithContext(target), s.Height?.WithContext(target), s.Mode)).ToArray());
    }
    public object Evaluate(BindableObject target, BindableProperty property) => target is DrawingElement element
        ? new DrawingCssContextValueSource(this, element, property,
            (_positions?.Any(p => Font(p.X) || Font(p.Y)) ?? false) || (_sizes?.Any(s => Font(s.Width) || Font(s.Height)) ?? false), false)
        : throw new ArgumentException("CSS background lengths require a drawing target.");
    private static bool Font(DrawingLength? length) => length is { } l && l.HasContext;
}

internal static class DrawingBrushGeometry
{
    internal static Rect Box(Rect area, Thickness inset)
    {
        var left = Math.Min(area.Width, inset.Left); var top = Math.Min(area.Height, inset.Top);
        return new(area.X + left, area.Y + top, Math.Max(0, area.Width - left - inset.Right), Math.Max(0, area.Height - top - inset.Bottom));
    }
    internal static CornerRadius InnerCorners(Rect area, CornerRadius outer, Thickness inset)
    {
        // Normalize the outer contour first, then subtract each side independently.
        var factor = 1d;
        void Limit(double available, double sum) { if (sum > 0) factor = Math.Min(factor, available / sum); }
        Limit(area.Width, Math.Max(0, outer.TopLeft) + Math.Max(0, outer.TopRight));
        Limit(area.Width, Math.Max(0, outer.BottomLeft) + Math.Max(0, outer.BottomRight));
        Limit(area.Height, Math.Max(0, outer.TopLeftY) + Math.Max(0, outer.BottomLeftY));
        Limit(area.Height, Math.Max(0, outer.TopRightY) + Math.Max(0, outer.BottomRightY));
        double Radius(double radius, double side) => Math.Max(0, Math.Max(0, radius) * factor - side);
        return new(Radius(outer.TopLeft, inset.Left), Radius(outer.TopRight, inset.Right), Radius(outer.BottomRight, inset.Right), Radius(outer.BottomLeft, inset.Left),
            Radius(outer.TopLeftY, inset.Top), Radius(outer.TopRightY, inset.Top), Radius(outer.BottomRightY, inset.Bottom), Radius(outer.BottomLeftY, inset.Bottom));
    }
    internal static Size TileSize(Size area, DrawingBrushSize size, DrawingBrushRepeat repeat, DrawingImageBrush? image = null)
    {
        var natural = image is null ? area : new Size(image.Source.Width, image.Source.Height);
        var ratio = natural.Height > 0 ? natural.Width / natural.Height : 1;
        double width, height;
        if (size.Mode != DrawingBrushSizeMode.Explicit)
        {
            if (image is null) return area;
            var scale = size.Mode == DrawingBrushSizeMode.Cover ? Math.Max(area.Width / natural.Width, area.Height / natural.Height) : Math.Min(area.Width / natural.Width, area.Height / natural.Height);
            width = natural.Width * scale; height = natural.Height * scale;
        }
        else
        {
            width = size.Width?.Resolve(area.Width) ?? (size.Height is { } h && image is not null ? h.Resolve(area.Height) * ratio : natural.Width);
            height = size.Height?.Resolve(area.Height) ?? (size.Width is not null && image is not null ? width / ratio : natural.Height);
        }
        if (width <= 0 || height <= 0) return default;
        if (repeat.X == DrawingBrushRepeatMode.Round)
        { var next = area.Width / Math.Max(1, Math.Floor(area.Width / width + .5)); if (image is not null && size.Height is null && repeat.Y != DrawingBrushRepeatMode.Round) height *= next / width; width = next; }
        if (repeat.Y == DrawingBrushRepeatMode.Round)
        { var next = area.Height / Math.Max(1, Math.Floor(area.Height / height + .5)); if (image is not null && size.Width is null && repeat.X != DrawingBrushRepeatMode.Round) width *= next / height; height = next; }
        return new(width, height);
    }
    internal static (double Start, double Stride, int Count) Axis(double area, double tile, double position, DrawingBrushRepeatMode repeat)
        => Axis(area, tile, position, repeat, 0, area);
    internal static (double Start, double Stride, int Count) Axis(double area, double tile, double position, DrawingBrushRepeatMode repeat, double visibleStart, double visibleEnd)
    {
        if (double.IsNaN(area) || double.IsInfinity(area) || double.IsNaN(tile) || double.IsInfinity(tile) || double.IsNaN(position) || double.IsInfinity(position) || area < 0 || visibleEnd <= visibleStart || tile <= 0) return default;
        if (repeat == DrawingBrushRepeatMode.Space)
        { var count = Math.Floor(area / tile); if (count >= 2) return (0, tile + (area - count * tile) / (count - 1), Checked(count)); repeat = DrawingBrushRepeatMode.NoRepeat; }
        if (repeat == DrawingBrushRepeatMode.NoRepeat) return (position, tile, 1);
        if (repeat == DrawingBrushRepeatMode.Round) position = 0;
        var start = position + Math.Floor((visibleStart - position) / tile) * tile;
        return (start, tile, Checked(Math.Ceiling((visibleEnd - start) / tile)));
    }
    private static int Checked(double count) => count > 65536 ? throw new InvalidOperationException("CSS background exceeds the 65536 visible-tile budget.") : (int)count;
}

/// <summary>One positioned paint layer with an independent visible region.</summary>
internal sealed class DrawingPlacedBrush(Brush image, DrawingBrushPosition position, DrawingBrushSize size, DrawingBrushRepeat repeat,
    Thickness originInset = default, Thickness clipInset = default) : Brush
{
    internal void Draw(IDrawingContext context, Rect area, CornerRadius corners = default)
    {
        var origin = DrawingBrushGeometry.Box(area, originInset); var clipping = DrawingBrushGeometry.Box(area, clipInset);
        if (clipping.IsEmpty) return;
        var tile = DrawingBrushGeometry.TileSize(new(origin.Width, origin.Height), size, repeat, image as DrawingImageBrush);
        var x = DrawingBrushGeometry.Axis(origin.Width, tile.Width, position.X.Resolve(origin.Width - tile.Width), repeat.X, clipping.X - origin.X, clipping.Right - origin.X);
        var y = DrawingBrushGeometry.Axis(origin.Height, tile.Height, position.Y.Resolve(origin.Height - tile.Height), repeat.Y, clipping.Y - origin.Y, clipping.Bottom - origin.Y);
        if ((long)x.Count * y.Count > 65536) throw new InvalidOperationException("CSS background exceeds the 65536 visible-tile budget.");
        var brush = image is DrawingImageBrush bitmap ? new DrawingImageBrush(bitmap.Image, bitmap.Source, ImageStretch.Fill, sampling: bitmap.Sampling,
            tileModeX: DrawingImageTileMode.None, tileModeY: DrawingImageTileMode.None) : image;
        using var state = context.Save();
        var inner = DrawingBrushGeometry.InnerCorners(area, corners, clipInset);
        if (inner.IsZero) context.ClipRectangle(clipping);
        else if (context is IRoundedRectangleClipDrawingContext || context is IPathClipDrawingContext) DrawingRoundedRectangle.ClipOrPath(context, clipping, inner);
        else throw new NotSupportedException("Rounded CSS background areas require path clipping.");
        for (var row = 0; row < y.Count; row++) for (var column = 0; column < x.Count; column++)
            DrawingBrushPainter.FillRectangle(context, new(origin.X + x.Start + column * x.Stride, origin.Y + y.Start + row * y.Stride, tile.Width, tile.Height), brush);
    }
    protected override bool EqualsCore(Brush other) => ReferenceEquals(this, other) || other is DrawingPlacedBrush value &&
        image.Equals(value.Image) && position.Equals(value.Position) && size.Equals(value.Size) && repeat.Equals(value.Repeat) && originInset.Equals(value.OriginInset) && clipInset.Equals(value.ClipInset);
    private Brush Image => image;
    internal Brush Paint => image;
    private DrawingBrushPosition Position => position;
    private DrawingBrushSize Size => size;
    private DrawingBrushRepeat Repeat => repeat;
    private Thickness OriginInset => originInset;
    private Thickness ClipInset => clipInset;
    protected override int GetHashCodeCore() => image.GetHashCode() ^ position.GetHashCode() ^ size.GetHashCode() ^ repeat.GetHashCode() ^ originInset.GetHashCode() ^ clipInset.GetHashCode();
}
