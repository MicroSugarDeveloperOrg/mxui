using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional immutable visual effect chain for external drawing elements.</summary>
public interface IDrawingEffectState
{
    IDrawingEffectChain Effects { get; set; }
}
