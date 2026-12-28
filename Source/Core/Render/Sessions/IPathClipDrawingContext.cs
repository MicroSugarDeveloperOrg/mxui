namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional path-clipping capability on the current drawing context.
/// Query with a type check; support depends on the backend, not the platform alone.</summary>
public interface IPathClipDrawingContext : IDrawingContext
{
    /// <summary>Intersect the existing clip with the filled path under the current transform.
    /// Open figures close implicitly; an empty path clips all drawing. Later transforms do not
    /// move this clip. Save/restore restores it without removing the host's original clip.
    /// The path is not modified. Valid only during the owning session on its UI thread.</summary>
    void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero);
}
