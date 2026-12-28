namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// How a layer's pixels combine with what is already drawn (standard BitmapBlendingMode). The Porter-Duff modes
/// (Source ... Plus) composite by coverage; the rest are the W3C compositing blend modes, applied with source-over.
/// </summary>
public enum DrawingBlendMode
{
    SourceOver,
    Source,
    Destination,
    DestinationOver,
    SourceIn,
    DestinationIn,
    SourceOut,
    DestinationOut,
    SourceAtop,
    DestinationAtop,
    Xor,
    Plus,
    Screen,
    Overlay,
    Darken,
    Lighten,
    ColorDodge,
    ColorBurn,
    HardLight,
    SoftLight,
    Difference,
    Exclusion,
    Multiply,
    Hue,
    Saturation,
    Color,
    Luminosity,
}

/// <summary>
/// Optional backend capability: an isolated layer composited onto the target with an opacity and a blend mode when
/// the returned state is disposed (LIFO). Element blend modes use it directly; an opacity mask is a nested
/// <see cref="DrawingBlendMode.DestinationIn"/> layer filled with the mask brush, so masks accept any brush the
/// ordinary painter can fill. Backends map it to native layers (Skia SaveLayer, CG transparency layers, Cairo groups,
/// Canvas2D offscreen canvases, Direct2D / Win2D layers and effects, GPU passes).
/// </summary>
public interface IBlendLayerDrawingContext : IDrawingContext
{
    /// <summary>Whether <paramref name="mode"/> composites natively; unsupported modes fall back to source-over.</summary>
    bool SupportsBlendMode(DrawingBlendMode mode);
    /// <summary>Begins a layer; <paramref name="sourceBounds"/> (local) bounds it when known.</summary>
    IDrawingState PushBlendLayer(double opacity, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes);
}
