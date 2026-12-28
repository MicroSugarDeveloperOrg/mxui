using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

// Dragging the knob (standard ToggleSwitch :dragging). The control owns the gesture and publishes the knob position;
// the template presenter (PART_Switch) draws the knob there and animates to the committed side on release.
[DrawingPseudoClasses("dragging")]
[DrawingTemplatePart("PART_Switch", typeof(DrawingSwitchPresenter), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingSwitch
{
    private static readonly BindablePropertyKey<DrawingSwitch, double> KnobDragPositionKey =
        BindableProperty<DrawingSwitch, double>.CreateReadOnly(nameof(KnobDragPosition), double.NaN);
    /// <summary>Knob position from 0 (off side) to 1 (on side) while the knob is dragged; NaN otherwise. Templates bind
    /// it to <see cref="DrawingSwitchPresenter.DragPosition"/>.</summary>
    public static readonly BindableProperty<DrawingSwitch, double> KnobDragPositionProperty = KnobDragPositionKey.BindableProperty;
    public double KnobDragPosition => GetValue(KnobDragPositionProperty);
    public bool IsDragging => !double.IsNaN(KnobDragPosition);
    /// <summary>Horizontal movement (DIP) before a press becomes a knob drag.</summary>
    public const double DragThreshold = 4;

    private DrawingSwitchPresenter? _track;
    private int? _dragPointer;
    private double _dragStartX, _dragStartPosition;

    public DrawingSwitch()
    {
        // Subscribed after DrawingButton's own handlers: a release first clicks (Toggle commits the drag), then ends it here.
        PointerPressed += (_, e) =>
        {
            if (!CanActivate || e.X is not double x || e.Button is not (MouseButton.Left or MouseButton.None)) return;
            _dragPointer = e.PointerId ?? 0; _dragStartX = x; _dragStartPosition = IsChecked == true ? 1 : 0;
        };
        PointerMoved += (_, e) =>
        {
            if (_dragPointer != (e.PointerId ?? 0) || e.X is not double x) return;
            if (!CanActivate) { EndDrag(); return; }
            var dx = DrawingFlowLayout.IsRightToLeft(this) ? _dragStartX - x : x - _dragStartX;
            if (!IsDragging && Math.Abs(dx) < DragThreshold) return;
            var size = _track is { IsDisposed: false } track ? track.LayoutRect : LayoutRect;
            var travel = Math.Max(1, size.Width - size.Height);
            SetDragPosition(Math.Max(0, Math.Min(1, _dragStartPosition + dx / travel)));
        };
        PointerReleased += (_, e) => { if (!e.IsSecondaryMouseButton && _dragPointer == (e.PointerId ?? 0)) { CommitDrag(); EndDrag(); } };
        PointerCancelled += (_, _) => EndDrag();
        LostFocus += (_, _) => { if (_dragPointer is null) EndDrag(); };
    }

    private void SetDragPosition(double position)
    {
        var started = !IsDragging;
        SetValue(KnobDragPositionKey, position);
        if (started) { RaisePropertyChanged(nameof(IsDragging)); InvalidateVisual(); }
    }

    // A drag ends on the side nearer the knob; a plain click keeps toggling.
    private bool CommitDrag()
    {
        if (!IsDragging) return false;
        var target = KnobDragPosition >= .5;
        EndDrag();
        if (CanActivate) IsChecked = target;
        return true;
    }

    private void EndDrag()
    {
        _dragPointer = null;
        if (!IsDragging) return;
        SetValue(KnobDragPositionKey, double.NaN);
        RaisePropertyChanged(nameof(IsDragging)); InvalidateVisual();
    }

    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsDragging) yield return "dragging";
    }

    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    { base.OnApplyTemplate(e); _track = e.NameScope.Find<DrawingSwitchPresenter>("PART_Switch"); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { EndDrag(); _track = null; base.OnTemplateRemoving(e); }
}
