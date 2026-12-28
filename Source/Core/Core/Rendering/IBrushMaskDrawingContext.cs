using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional native brush-mask capability for backends without arbitrary Porter-Duff layers.</summary>
public interface IBrushMaskDrawingContext : IBlendLayerDrawingContext
{
    /// <summary>Starts an isolated, alpha-masked layer composited with <paramref name="blendMode"/>. The brush maps to
    /// <paramref name="maskBounds"/> in local coordinates. Returns null without changing state when this brush cannot
    /// be represented; the caller then uses its ordinary blend-layer fallback.</summary>
    IDrawingState? TryPushMaskedLayer(Brush mask, Rect maskBounds, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes);
}
