namespace MicroSugar.Mxui.DrawControls;

/// <summary>Virtual content with an extent separate from its realized viewport; not limited to item controls.</summary>
public interface IDrawingSpatialViewport
{
    Size Extent { get; }
    Rect Viewport { get; }
    void SetViewport(Rect viewport);
}
