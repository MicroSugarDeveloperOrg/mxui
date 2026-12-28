namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional isolated group compositing. The scope draws into a transparent layer and
/// applies opacity once when disposed, preserving overlap within the group.</summary>
public interface IOpacityLayerDrawingContext : IDrawingContext
{
    /// <summary>Begin a nested group layer. Dispose in LIFO order before ending the session.</summary>
    IDrawingState PushOpacity(double opacity);
}

/// <summary>Optional conservative local ink bounds for an isolated opacity group.
/// Unknown bounds continue to use the unbounded capability.</summary>
public interface IBoundedOpacityLayerDrawingContext : IOpacityLayerDrawingContext
{
    IDrawingState PushOpacity(double opacity, Rect sourceBounds);
}
