using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immutable source-over layers in CSS front-to-back order.</summary>
public sealed class DrawingLayeredBrush : Brush
{
    public IReadOnlyList<Brush> Layers { get; }
    public DrawingLayeredBrush(params Brush[] layers)
    {
        if (layers is null || layers.Length is < 1 or > 17 || layers.Any(layer => layer is null || layer is DrawingLayeredBrush))
            throw new ArgumentException("A background supports 16 image layers plus its color.", nameof(layers));
        Layers = Array.AsReadOnly((Brush[])layers.Clone());
    }
    protected override bool EqualsCore(Brush other) => ReferenceEquals(this, other) || other is DrawingLayeredBrush value && Layers.SequenceEqual(value.Layers);
    protected override int GetHashCodeCore() => Layers.Aggregate(17, (hash, layer) => unchecked(hash * 31 + layer.GetHashCode()));
}
