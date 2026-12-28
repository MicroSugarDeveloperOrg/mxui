namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    private DrawingToolTipService? _toolTips;
    private void TrackToolTip(IDrawingElement? hit)
    {
        if (_captures.Count != 0 && MouseCaptureTarget is null) { HideToolTip(); return; }
        (_toolTips ??= new(this)).Track(hit is not null && CanUsePointerTarget(hit) ? hit : null);
    }
    private void AdvanceToolTip(TimeSpan delta) => _toolTips?.Advance(delta);
    private void HideToolTip() => _toolTips?.Hide();
    // Standard ToolTip.IsOpen on an element (DrawingToolTip.TipIsOpen).
    internal void OpenToolTip(DrawingElement target) { if (!IsDisposed) (_toolTips ??= new(this)).OpenFor(target); }
    internal void CloseToolTip(DrawingElement target) => _toolTips?.CloseFor(target);
}
