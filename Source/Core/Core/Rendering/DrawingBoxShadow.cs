using System.Collections;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>A CSS box shadow. BlurRadius is the CSS blur radius (sigma = radius / 2), not a filter sigma.
/// A null color uses the border's foreground (CSS currentColor). Positive spread grows an outer shadow
/// and shrinks an inset shadow's hole. All lengths use logical pixels.</summary>
public sealed class DrawingBoxShadow
{
    public double OffsetX { get; }
    public double OffsetY { get; }
    public double BlurRadius { get; }
    public double SpreadRadius { get; }
    public Color? Color { get; }
    public bool IsInset { get; }
    public DrawingBoxShadow(double offsetX, double offsetY, double blurRadius = 0, double spreadRadius = 0,
        Color? color = null, bool isInset = false)
    {
        if (!Finite(offsetX) || !Finite(offsetY) || !Finite(blurRadius) || blurRadius < 0 || !Finite(spreadRadius))
            throw new ArgumentOutOfRangeException(nameof(blurRadius), "Shadow lengths must be finite and blur must be nonnegative.");
        OffsetX = offsetX; OffsetY = offsetY; BlurRadius = blurRadius; SpreadRadius = spreadRadius;
        Color = color; IsInset = isInset;
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}

/// <summary>Immutable CSS paint order: the first shadow is on top of subsequent shadows.</summary>
public sealed class DrawingBoxShadowCollection : IReadOnlyList<DrawingBoxShadow>
{
    public static DrawingBoxShadowCollection Empty { get; } = new();
    private readonly DrawingBoxShadow[] _items;
    public DrawingBoxShadowCollection(params DrawingBoxShadow[] shadows)
    {
        if (shadows is null) throw new ArgumentNullException(nameof(shadows));
        _items = (DrawingBoxShadow[])shadows.Clone();
        foreach (var item in _items) if (item is null) throw new ArgumentException("A shadow cannot be null.", nameof(shadows));
    }
    public int Count => _items.Length;
    public DrawingBoxShadow this[int index] => _items[index];
    public IEnumerator<DrawingBoxShadow> GetEnumerator() => ((IEnumerable<DrawingBoxShadow>)_items).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
