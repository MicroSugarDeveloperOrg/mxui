namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional composited opacity for an element and its entire visual subtree.</summary>
public interface IDrawingOpacityState
{
    /// <summary>Group opacity in [0, 1]. Does not change layout, visibility, or hit testing.</summary>
    double Opacity { get; set; }
}
