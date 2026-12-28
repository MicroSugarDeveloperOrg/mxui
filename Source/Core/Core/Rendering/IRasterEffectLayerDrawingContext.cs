namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional subtree-layer effects capability. A backend may use a native compositor or
/// capture its own surface and apply the shared managed pixel kernels. Effects never read the
/// native controls behind the drawing surface.</summary>
public interface IRasterEffectLayerDrawingContext
{
    IDrawingState PushBlur(double sigma, long budgetBytes);
    IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        MicroSugar.Mxui.Media.Color color, long budgetBytes);
}

/// <summary>Optional local-space source bounds for raster effects. Backends without this
/// capability retain full-surface capture.</summary>
public interface IBoundedRasterEffectLayerDrawingContext : IRasterEffectLayerDrawingContext
{
    IDrawingState PushBlur(double sigma, long budgetBytes, Rect sourceBounds);
    IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        MicroSugar.Mxui.Media.Color color, long budgetBytes, Rect sourceBounds);
}

/// <summary>
/// Optional epoch-keyed raster effects. A backend implementing this declares a cache whose
/// entries are keyed by the <see cref="EffectLayerKey"/> (element identity + epoch): when the
/// epoch is unchanged the backend may reuse the previous filtered result and skip the layer
/// readback, pixel hashing and CPU filter entirely.
/// </summary>
public interface IElementKeyedRasterEffectLayerDrawingContext : IRasterEffectLayerDrawingContext
{
    IDrawingState PushBlur(double sigma, long budgetBytes, Rect sourceBounds, EffectLayerKey key);
    IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        MicroSugar.Mxui.Media.Color color, long budgetBytes, Rect sourceBounds, EffectLayerKey key);
}

/// <summary>Optional epoch reuse when a subtree cannot supply conservative ink bounds.
/// Captures retain the backend's full-target behavior.</summary>
public interface IUnboundedElementKeyedRasterEffectLayerDrawingContext : IElementKeyedRasterEffectLayerDrawingContext
{
    IDrawingState PushBlur(double sigma, long budgetBytes, EffectLayerKey key);
    IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        MicroSugar.Mxui.Media.Color color, long budgetBytes, EffectLayerKey key);
}
