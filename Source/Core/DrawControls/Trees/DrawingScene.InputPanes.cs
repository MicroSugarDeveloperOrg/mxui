namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    private Dictionary<IDrawingElement, Rect>? _drawingInputPanes;
    private Rect[] _drawingInputPaneRegions = Array.Empty<Rect>();
    // Scene-local overlays are independent from the platform's observed native
    // WindowEnvironment. Their actual placed bounds are withdrawn on unmount.
    internal IReadOnlyList<Rect> DrawingInputPaneRegions => _drawingInputPaneRegions;
    internal event EventHandler? DrawingInputPanesChanged;
    internal void SetDrawingInputPane(IDrawingElement owner, Rect? bounds)
    {
        if (IsDisposed) return;
        if (bounds is not { IsEmpty: false } region)
        {
            if (_drawingInputPanes?.Remove(owner) != true) return;
        }
        else
        {
            if (_drawingInputPanes?.TryGetValue(owner, out var previous) == true && previous == region) return;
            (_drawingInputPanes ??= new(DrawingElementIdentityComparer.Instance))[owner] = region;
        }
        _drawingInputPaneRegions = _drawingInputPanes?.Values.ToArray() ?? Array.Empty<Rect>();
        DrawingInputPanesChanged?.Invoke(this, EventArgs.Empty);
        if (!IsDisposed && _popups?.HasOpenPopups == true) InvalidateMeasure();
    }
    private void ClearDrawingInputPanes()
    { _drawingInputPanes?.Clear(); _drawingInputPaneRegions = Array.Empty<Rect>(); DrawingInputPanesChanged = null; }
}
