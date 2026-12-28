using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

// Pointer capture loss, press-and-hold, cancellable focus changes and committed text input
// (standard InputElement events; see DrawingInputRoutedEvents).
public sealed partial class DrawingScene : ITouchPadGestureTarget
{
    private const double HoldDelaySeconds = .6, HoldSlop = 8;
    private IDrawingElement? _holdTarget;
    private PointerEventArgs? _holdPress;
    private long _holdStarted;
    private int _holdId;
    private bool _holdActive;

    private static void RaiseCaptureLost(IDrawingElement target, int pointerId)
    {
        if (target.IsDisposed) return;
        DrawingInputRoutedEvents.RaisePointer(target, DrawingInputRoutedEvents.PointerCaptureLost,
            new PointerEventArgs(PointerPhase.Cancelled, PointerDeviceType.Unknown) { PointerId = pointerId });
    }

    private void TrackHold(IDrawingElement target, PointerEventArgs press)
    {
        EndHold(null, completed: false);
        if (press.X is not double || press.Y is not double) return;
        DrawingElement? settings = null;
        for (var node = target; node is not null && settings is null; node = node.VisualParent) settings = node as DrawingElement;
        if (settings is null || !settings.IsHoldingEnabled) return;
        if (press.Device is not (PointerDeviceType.Touch or PointerDeviceType.Pen) && !(press.Device == PointerDeviceType.Mouse && settings.IsHoldWithMouseEnabled)) return;
        _holdTarget = target; _holdPress = press; _holdId = press.PointerId ?? 0; _holdActive = false;
        _holdStarted = MxuiApplication.Timestamp(); RequestContinuationFrame();
    }

    private void MoveHold(PointerEventArgs args)
    {
        if (_holdTarget is null || (args.PointerId ?? 0) != _holdId || _holdPress is not { X: double x0, Y: double y0 }) return;
        if (args.X is not double x || args.Y is not double y || Math.Abs(x - x0) > HoldSlop || Math.Abs(y - y0) > HoldSlop)
            EndHold(_holdId, completed: false);
    }

    internal void AdvanceHold()
    {
        if (_holdTarget is not { } target || _holdActive) return;
        if (!CanUsePointerTarget(target) || !Usable(target) || !ReferenceEquals(GetCapturedElement(_holdId), target)) { EndHold(null, completed: false); return; }
        var elapsed = (MxuiApplication.Timestamp() - _holdStarted) / (double)System.Diagnostics.Stopwatch.Frequency;
        if (elapsed < HoldDelaySeconds) { RequestContinuationFrame(); return; }
        _holdActive = true;
        // A handled hold owns the gesture: the long-press context menu does not also open.
        if (RaiseHolding(target, _holdPress!, HoldingState.Started).Handled) CancelContextPress();
    }

    private void EndHold(int? pointerId, bool completed)
    {
        if (_holdTarget is not { } target || pointerId is int id && id != _holdId) return;
        var active = _holdActive; var press = _holdPress!;
        _holdTarget = null; _holdPress = null; _holdActive = false;
        if (!active || !CanUsePointerTarget(target) || !Usable(target)) return;
        RaiseHolding(target, press, completed ? HoldingState.Completed : HoldingState.Canceled);
        // The hold turned into another gesture: a long-press menu must not open for it.
        if (!completed && CanUsePointerTarget(target) && Usable(target)) DrawingTree.RaiseEvent(target, DrawingInputRoutedEvents.ContextCanceled, new DrawingRoutedEventArgs());
    }

    /// <summary>Routes a platform touchpad gesture from the element under its position (without one: hover, else focus).</summary>
    public void OnTouchPadGesture(TouchPadGestureEventArgs e)
    {
        if (e is null) throw new ArgumentNullException(nameof(e));
        if (IsDisposed) return;
        using var presentation = DrawingPresentationScope.Enter();
        using var update = BeginUpdate();
        var pointer = new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = e.X, Y = e.Y, Modifiers = e.Modifiers };
        // A positioned gesture goes to what is under it; only position-less gestures fall back to hover, then focus.
        var target = e.X is double && e.Y is double ? Target(pointer) : _hovered ?? _focused;
        if (target is null || !Usable(target)) return;
        var routed = new DrawingTouchPadGestureEventArgs(e.Kind, new Point(e.DeltaX, e.DeltaY), e.X is null || e.Y is null ? pointer : Local(pointer, target));
        DrawingTree.RaiseEvent(target, e.Kind switch
        {
            TouchPadGestureKind.Magnify => DrawingInputRoutedEvents.PointerTouchPadGestureMagnify,
            TouchPadGestureKind.Rotate => DrawingInputRoutedEvents.PointerTouchPadGestureRotate,
            _ => DrawingInputRoutedEvents.PointerTouchPadGestureSwipe
        }, routed);
        e.Handled |= routed.Handled;
    }

    /// <summary>Asks the current capture owner whether capture may move to <paramref name="next"/>.</summary>
    private static bool ConfirmCaptureChange(IDrawingElement owner, int pointerId, IDrawingElement? next)
    {
        if (owner.IsDisposed) return true;
        var args = new DrawingPointerCaptureChangingEventArgs(pointerId, next);
        DrawingTree.RaiseEvent(owner, DrawingInputRoutedEvents.PointerCaptureChanging, args);
        return !args.Cancel;
    }

    private DrawingHoldingEventArgs RaiseHolding(IDrawingElement target, PointerEventArgs press, HoldingState state)
    {
        var args = new DrawingHoldingEventArgs(state, Local(press, target));
        DrawingTree.RaiseEvent(target, DrawingInputRoutedEvents.Holding, args);
        return args;
    }

    /// <summary>LosingFocus on the current element, then GettingFocus on the next; either can cancel the move.</summary>
    private bool ConfirmFocusChange(IDrawingElement? current, IDrawingElement next)
    {
        if (current is not null && Usable(current))
        {
            var losing = new DrawingFocusChangingEventArgs(current, next);
            DrawingTree.RaiseEvent(current, DrawingInputRoutedEvents.LosingFocus, losing);
            if (losing.Cancel) return false;
        }
        var getting = new DrawingFocusChangingEventArgs(current, next);
        DrawingTree.RaiseEvent(next, DrawingInputRoutedEvents.GettingFocus, getting);
        return !getting.Cancel;
    }

    /// <summary>Routes committed text from the focused element; a handled event is not inserted.</summary>
    private bool RouteTextInput(IDrawingElement focused, TextInputEventArgs input)
    {
        if (input.Action != TextInputAction.Insert || input.Text.Length == 0) return false;
        var routed = new DrawingTextInputEventArgs(input.Text);
        DrawingTree.RaiseEvent(focused, DrawingInputRoutedEvents.TextInput, routed);
        if (routed.Handled) input.Handled = true;
        return routed.Handled;
    }
}
