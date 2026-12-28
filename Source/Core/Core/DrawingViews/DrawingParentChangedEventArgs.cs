namespace MicroSugar.Mxui.DrawControls;

/// <summary>Describes a committed parent-link change in a drawing tree.</summary>
public sealed class DrawingParentChangedEventArgs(
    IDrawingElement? oldParent,
    IDrawingElement? newParent) : EventArgs
{
    public IDrawingElement? OldParent { get; } = oldParent;
    public IDrawingElement? NewParent { get; } = newParent;
}
