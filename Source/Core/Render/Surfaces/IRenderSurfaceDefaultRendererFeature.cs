namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional platform-native default for drawing-content adapters. An application-supplied
/// DrawingContentView renderer decorator takes precedence; direct renderer attachments are unchanged.</summary>
public interface IRenderSurfaceDefaultRendererFeature : IRenderSurfaceFeature
{
    IRenderSurfaceRenderer DecorateRenderer(IRenderSurfaceRenderer renderer);
}
