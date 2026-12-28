namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional touch selection UI. Handle geometry is derived from the active backend's shaped text.</summary>
public interface IDrawingTextSelectionInteraction
{
    bool IsSelectionHandlesEnabled { get; set; }
    bool AreSelectionHandlesVisible { get; }
}
