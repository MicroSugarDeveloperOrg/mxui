namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Optional 3D-projection capability (Rotate3DTransform and other perspective transforms). Drawing issued inside the
/// returned scope is captured in the current local coordinates and, when the scope closes, composited through
/// <c>transform</c> (local → local). <c>sourceBounds</c> bounds the captured content when known.
/// Backends map it to a native perspective path (Skia perspective matrix, GPU textured quad, CSS matrix3d, Android
/// Matrix); <c>key</c> lets a backend reuse the captured layer while the subtree is unchanged.
/// </summary>
public interface IProjectiveDrawingContext
{
    IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key);
}
