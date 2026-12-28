namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>An optional drawing backend paints independent layers for its host, so a layer has the same text, edges and
/// images as the scene it replaces. Text layouts belong to one backend: another one cannot draw them.</summary>
internal interface ICompositionLayerPixels
{
    /// <summary>Tightly packed premultiplied BGRA pixels, or null when the backend cannot represent them in 8 bits.</summary>
    byte[]? PaintLayer(RenderSurfaceInfo info, Action<IDrawingContext> painter);
}
