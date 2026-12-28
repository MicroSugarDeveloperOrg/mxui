namespace MicroSugar.Mxui.DrawControls;

/// <summary>Two-axis viewport with sparse realization. Extent and item bounds are content-space DIP.</summary>
public interface IDrawingSpatialItemsControl : IDrawingItemsControl, IDrawingSpatialViewport
{
    Rect GetItemBounds(int index);
    int GetNeighbor(int index, Input.Key direction);
    int CurrentIndex { get; }
    bool FocusItem(int index);
}
[MicroSugar.Mxui.Markup.XamlValue("spatial-layout")]
public enum DrawingSpatialLayout { Vertical, Horizontal, UniformGrid, Wrap }
