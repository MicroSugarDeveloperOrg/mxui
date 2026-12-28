namespace MicroSugar.Mxui.Input;

internal enum DragPhase { Enter, Over, Leave, Drop }

/// <summary>Drawn content that raises its own routed drag events. X and Y of the arguments are in its coordinates.</summary>
internal interface IDrawingDragHost
{
    void RouteDrag(DragPhase phase, DragEventArgs args);
}
