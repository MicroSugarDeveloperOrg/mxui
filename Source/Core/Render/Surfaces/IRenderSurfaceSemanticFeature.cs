using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional native accessibility bridge for handler-free drawing content.</summary>
public interface IRenderSurfaceSemanticFeature : IRenderSurfaceFeature
{
    void SetSemanticRoot(IDrawingContent? content);
}
