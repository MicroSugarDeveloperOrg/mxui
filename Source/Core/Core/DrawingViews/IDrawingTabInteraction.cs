namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingTabInteraction
{
    bool IsTabCloseEnabled { get; set; }
    bool IsTabReorderEnabled { get; set; }
    double HeaderScrollOffset { get; }
    void ScrollHeaders(double delta);
    bool CloseTab(int index);
    bool MoveTab(int fromIndex, int toIndex);
}
public sealed class DrawingTabClosingEventArgs(object? item, int index) : EventArgs
{
    public object? Item { get; } = item;
    public int Index { get; } = index;
    public bool Cancel { get; set; }
}
