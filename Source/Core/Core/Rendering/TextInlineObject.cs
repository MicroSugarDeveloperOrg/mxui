using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Immutable, backend-independent inline ink. Owns no native handles or drawing session.
/// Its single U+FFFC slot is atomic for line breaking, caret movement and selection.</summary>
public abstract class TextInlineObject
{
    private readonly Size _size;
    private readonly double _baseline;
    public virtual Size Size => _size;
    public virtual double Baseline => _baseline;
    protected TextInlineObject(Size size, double baseline)
    {
        if (!Finite(size.Width) || !Finite(size.Height) || size.Width < 0 || size.Height < 0 || !Finite(baseline) || baseline < 0 || baseline > size.Height) throw new ArgumentOutOfRangeException(nameof(size));
        _size = size; _baseline = baseline;
    }
    public abstract void Draw(IDrawingContext context, Point origin, Color foreground);
    public TextInlineObject Scale(double factor)
    {
        if (!Finite(factor) || factor <= 0) throw new ArgumentOutOfRangeException(nameof(factor));
        return factor == 1 ? this : new Scaled(this, factor, Size, Baseline);
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    internal TextInlineObject FreezeMetrics() => this is Scaled ? this : new Scaled(this, 1, Size, Baseline);
    private sealed class Scaled(TextInlineObject source, double factor, Size size, double baseline)
        : TextInlineObject(new(size.Width * factor, size.Height * factor), baseline * factor)
    {
        public override void Draw(IDrawingContext context, Point origin, Color foreground)
        { if (factor == 1) { source.Draw(context, origin, foreground); return; } using var state = context.Save(); context.ConcatTransform(DrawingTransform.Translation(origin.X, origin.Y).Concat(DrawingTransform.Scaling(factor, factor))); source.Draw(context, Point.Zero, foreground); }
    }
}
