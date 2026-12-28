using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Single-pointer drag primitive. User movement during a drag does not distort its deltas.</summary>
[DrawingPseudoClasses("dragging", "pressed")]
public class DrawingThumb : DrawingTemplatedControl, IDrawingThumb, IDrawingPointerInputOwner, IDrawingDragCaptureElement
{
    public virtual bool OwnsPointerInput => true;
    private int? _pointer; private Point _start, _last;
    private static readonly BindablePropertyKey<DrawingThumb, bool> DraggingKey =
        BindableProperty<DrawingThumb, bool>.CreateReadOnly(nameof(IsDragging), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingThumb, bool> IsDraggingProperty = DraggingKey.BindableProperty;
    public bool IsDragging => GetValue(IsDraggingProperty);
    bool IDrawingDragCaptureElement.IsPointerDragging => IsDragging;
    public event EventHandler<DragStartedEventArgs>? DragStarted;
    public event EventHandler<DragDeltaEventArgs>? DragDelta;
    public event EventHandler<DragCompletedEventArgs>? DragCompleted;
    static DrawingThumb() => DrawingControlDrag.Register<DrawingThumb>();

    private DrawingControlDrag? _dragGesture;
    public DrawingThumb()
    {
        Focusable = true;
        PointerPressed += (_, e) =>
        {
            if (!IsInputEnabled || IsDragging || Position(e) is not Point p || (_dragGesture = DrawingControlDrag.Begin(this, e)) is null) return;
            _pointer = e.PointerId ?? 0; _start = _last = p; SetValue(DraggingKey, true); Focus();
            if (!IsDragging || IsDisposed) return; // Focus callbacks may cancel or dispose the drag.
            try { DragStarted?.Invoke(this, new(p.X, p.Y)); } catch { CancelDrag(); throw; }
        };
        PointerMoved += (_, e) =>
        {
            if (_pointer != (e.PointerId ?? 0) || Position(e) is not Point p) return;
            var previous = _last; _last = p;
            if (!p.Equals(previous)) DragDelta?.Invoke(this, new(p.X - previous.X, p.Y - previous.Y));
        };
        PointerReleased += (_, e) => { if (_pointer == (e.PointerId ?? 0) && _dragGesture?.End(e) == true) Complete(false); };
        PointerCancelled += (_, e) => { if (e.PointerId is null || _pointer == e.PointerId) CancelDrag(); };
        LostFocus += (_, _) => CancelDrag();
        Interactions.Changed += (_, _) => CancelDrag();
    }
    private Point? Position(PointerEventArgs e)
    {
        if (e.X is not double x || e.Y is not double y || !DrawingRangeBase.Finite(x) || !DrawingRangeBase.Finite(y)) return null;
        var point = DrawingPresentation.GetTransform(this).TransformPoint(new Point(x, y));
        return new Point(point.X + LayoutRect.X, point.Y + LayoutRect.Y);
    }
    public void CancelDrag() => Complete(true);
    private void Complete(bool canceled)
    {
        if (_pointer is null) return;
        var args = new DragCompletedEventArgs(_last.X - _start.X, _last.Y - _start.Y, canceled);
        _pointer = null; SetValue(DraggingKey, false); DragCompleted?.Invoke(this, args);
    }
    protected override void OnEffectiveInputStateChanged() { if (!IsInputEnabled) CancelDrag(); base.OnEffectiveInputStateChanged(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { CancelDrag(); base.OnVisualRootChanged(e); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e) { CancelDrag(); base.OnTemplateRemoving(e); }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var s in base.GetStyleStates()) yield return s; if (IsDragging) { yield return "dragging"; yield return "pressed"; } }
    protected override void OnDispose() { try { CancelDrag(); } finally { base.OnDispose(); } }
}
