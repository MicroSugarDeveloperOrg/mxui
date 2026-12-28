namespace MicroSugar.Mxui.DrawControls;

/// <summary>A committed mounted-root transition. Null means detached from an active root.</summary>
public sealed class DrawingRootChangedEventArgs(IDrawingRoot? oldRoot, IDrawingRoot? newRoot) : EventArgs
{
    public IDrawingRoot? OldRoot { get; } = oldRoot;
    public IDrawingRoot? NewRoot { get; } = newRoot;
}
