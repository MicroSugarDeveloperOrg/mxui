using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immutable paint and its per-layer placement for brush-valued properties.
/// Drawing elements supply their border, padding and font context automatically.</summary>
public sealed class DrawingLayoutBrush : Brush
{
    public Brush Paint { get; }
    public DrawingBrushOptions Options { get; }
    public DrawingBrushList<DrawingBrushPosition> Position => Options.Position;
    public DrawingBrushList<DrawingBrushSize> Size => Options.Size;
    public DrawingBrushList<DrawingBrushRepeat> Repeat => Options.Repeat;
    public DrawingBrushList<DrawingBrushBox> Origin => Options.Origin;
    public DrawingBrushList<DrawingBrushBox> Clip => Options.Clip;
    public DrawingLayoutBrush(Brush paint, DrawingBrushBox clip, DrawingBrushBox origin = DrawingBrushBox.BorderBox)
        : this(paint, origin: new DrawingBrushList<DrawingBrushBox>(origin), clip: new DrawingBrushList<DrawingBrushBox>(clip)) { }
    public DrawingLayoutBrush(Brush paint, DrawingBrushList<DrawingBrushPosition>? position = null,
        DrawingBrushList<DrawingBrushSize>? size = null, DrawingBrushList<DrawingBrushRepeat>? repeat = null,
        DrawingBrushList<DrawingBrushBox>? origin = null, DrawingBrushList<DrawingBrushBox>? clip = null)
        : this(paint,new DrawingBrushOptions(position,size,repeat,origin,clip)) { }
    public DrawingLayoutBrush(Brush paint, DrawingBrushOptions options)
    {
        if (paint is null || paint is DrawingLayoutBrush) throw new ArgumentException("A layout brush needs one nonnested paint.", nameof(paint));
        Paint = paint; Options = options ?? throw new ArgumentNullException(nameof(options));
    }
    internal Brush Resolve(DrawingElement? target)
        => DrawingBrushLayout.Compose(target,Paint,null,Options)!;
    protected override bool EqualsCore(Brush other) => ReferenceEquals(this,other) || other is DrawingLayoutBrush value && Paint.Equals(value.Paint) &&
        Position.Equals(value.Position) && Size.Equals(value.Size) && Repeat.Equals(value.Repeat) && Origin.Equals(value.Origin) && Clip.Equals(value.Clip);
    protected override int GetHashCodeCore() => Paint.GetHashCode() ^ Position.GetHashCode() ^ Size.GetHashCode() ^ Repeat.GetHashCode() ^ Origin.GetHashCode() ^ Clip.GetHashCode();
}
