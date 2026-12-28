using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional trait preserving compatibility with third-party IDrawingVisualState implementations.</summary>
public interface IDrawingTransformOrigin
{
    RelativePoint RenderTransformOrigin { get; }
    Transform? RenderTransformSource { get; }
}

/// <summary>Optional retained model transform for hot drawing/hit/semantic walks.</summary>
public interface IDrawingResolvedTransform
{
    DrawingTransform EffectiveRenderTransform { get; }
}
