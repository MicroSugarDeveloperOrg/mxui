namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Optional backend capability for retained subtree layers (standard CacheMode / BitmapCache, and layer reuse while only
/// an element's transform, opacity or projection animates). The key identifies the element and its content epoch (the
/// damage tracker advances it whenever anything in the subtree changes).
/// </summary>
public interface ICachedLayerDrawingContext : IDrawingContext
{
    /// <summary>Draws the retained layer for <paramref name="key"/> (local coordinates) when it exists for this epoch and
    /// is usable at the current scale; returns false when the subtree must be painted (and recorded).</summary>
    bool TryDrawCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale);
    /// <summary>Records the subtree drawn until the state is disposed into the retained layer for <paramref name="key"/>,
    /// then draws it. <paramref name="bounds"/> are the local ink bounds of the subtree.</summary>
    IDrawingState PushCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale, long budgetBytes);
}
