using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingTreeDataGridCell : IDrawingPresentationClip
{
    private Rect? _viewportClip;
    public Rect? PresentationClip => _viewportClip;

    internal void SetViewportClip(Rect? value)
    {
        if (_viewportClip == value)
            return;
        _viewportClip = value;
        InvalidateVisual();
    }
}

public partial class DrawingTreeDataGridColumnHeader : IDrawingPresentationClip
{
    private Rect? _viewportClip;
    public Rect? PresentationClip => _viewportClip;

    internal void SetViewportClip(Rect? value)
    {
        if (_viewportClip == value)
            return;
        _viewportClip = value;
        InvalidateVisual();
    }
}
