namespace MicroSugar.Mxui.DrawControls;

/// <summary>Color editing in a dropdown. Inline editors use IDrawingColorView.</summary>
public interface IDrawingColorPicker : IDrawingColorView
{
    bool IsDropDownOpen { get; set; }
}
