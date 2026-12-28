namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional placement notification for theme-owned motion; bounds are scene-local DIP.</summary>
public interface IDrawingPopupPlacementObserver
{
    void OnPopupPlaced(Rect previousBounds, Rect bounds);
}

/// <summary>Optional stacking order. Non-stacked and existing popup contracts are unchanged.</summary>
public interface IDrawingPopupStackOrder
{
    bool NewestFirst { get; }
}

public sealed class DrawingPopupPlacementEventArgs(Rect previousBounds, Rect bounds) : EventArgs
{
    public Rect PreviousBounds { get; } = previousBounds;
    public Rect Bounds { get; } = bounds;
}
