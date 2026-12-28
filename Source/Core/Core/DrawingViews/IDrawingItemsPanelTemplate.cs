namespace MicroSugar.Mxui.DrawControls;

/// <summary>Creates a fresh, detached, empty panel for generated item containers.</summary>
public interface IDrawingItemsPanelTemplate
{
    IDrawingContainer Create();
}
