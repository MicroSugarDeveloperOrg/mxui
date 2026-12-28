namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional mounted-root notifications, independent of visual Loaded/Unloaded.</summary>
public interface IDrawingRootAware : IDrawingElement
{
    IDrawingRoot? VisualRoot { get; }
    IDrawingRoot? LogicalRoot { get; }
    event EventHandler<DrawingRootChangedEventArgs>? VisualRootChanged;
    event EventHandler<DrawingRootChangedEventArgs>? LogicalRootChanged;
    void OnVisualRootChanged(DrawingRootChangedEventArgs e);
    void OnLogicalRootChanged(DrawingRootChangedEventArgs e);
}
