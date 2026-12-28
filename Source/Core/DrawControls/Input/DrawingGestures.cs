using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Swipe axes accepted by <see cref="DrawingGestures.SwipeAxesProperty"/>.</summary>
[Flags]
public enum SwipeAxes { None = 0, Horizontal = 1, Vertical = 2, Both = Horizontal | Vertical }
/// <summary>The direction of a swipe (from the dominant axis of the movement).</summary>
public enum SwipeDirection { Left, Right, Up, Down }

/// <summary>Two-contact pinch: cumulative <see cref="Scale"/> since the pinch began, about <see cref="ScaleOrigin"/>.</summary>
public sealed class PinchEventArgs(double scale, Point scaleOrigin) : EventArgs
{ public double Scale { get; } = scale; public Point ScaleOrigin { get; } = scaleOrigin; public bool Handled { get; set; } }
/// <summary>Swipe movement since the last event (<see cref="Delta"/>) and its direction.</summary>
public sealed class SwipeGestureEventArgs(Point delta, SwipeDirection direction) : EventArgs
{ public Point Delta { get; } = delta; public SwipeDirection SwipeDirection { get; } = direction; public bool Handled { get; set; } }
/// <summary>Pull distance from the press point along <see cref="PullDirection"/> (always non-negative).</summary>
public sealed class PullGestureEventArgs(Point delta, PullDirection direction) : EventArgs
{ public Point Delta { get; } = delta; public PullDirection PullDirection { get; } = direction; public bool Handled { get; set; } }
/// <summary>Scroll offset change for this movement (opposite to the pointer movement, like dragging content).</summary>
public sealed class ScrollGestureEventArgs(Point delta) : EventArgs
{ public Point Delta { get; } = delta; public bool Handled { get; set; } }
/// <summary>A scroll gesture released with speed: <see cref="Inertia"/> is the scroll velocity (DIP per second) the
/// recognizer continues with, raising further ScrollGesture steps until it comes to rest.</summary>
public sealed class ScrollGestureInertiaStartingEventArgs(Point inertia) : EventArgs
{ public Point Inertia { get; } = inertia; }

/// <summary>
/// Standard gesture recognizers (Pinch / Swipe / Pull / Scroll) as attached settings on any element; the element raises
/// <see cref="DrawingElement.Pinch"/>, <see cref="DrawingElement.SwipeGesture"/>, <see cref="DrawingElement.PullGesture"/>,
/// <see cref="DrawingElement.ScrollGesture"/> and their *Ended events. Pinch uses two touch contacts; swipe, pull and scroll
/// follow one pointer (touch or pen; the mouse only with <see cref="SwipeMouseEnabledProperty"/> for swipes, and always
/// for pull and scroll) once it moves past a 4 px start distance.
/// </summary>
public static class DrawingGestures
{
    public static readonly BindableProperty<DrawingElement, bool> PinchProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached("Pinch", false, propertyChanged: static (e, _, _) => Update(e));
    public static readonly BindableProperty<DrawingElement, SwipeAxes> SwipeAxesProperty =
        BindableProperty<DrawingElement, SwipeAxes>.CreateAttached("SwipeAxes", SwipeAxes.None, propertyChanged: static (e, _, _) => Update(e));
    public static readonly BindableProperty<DrawingElement, double> SwipeThresholdProperty =
        BindableProperty<DrawingElement, double>.CreateAttached("SwipeThreshold", 0d, validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v));
    public static readonly BindableProperty<DrawingElement, bool> SwipeMouseEnabledProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached("SwipeMouseEnabled", false);
    public static readonly BindableProperty<DrawingElement, PullDirection?> PullProperty =
        BindableProperty<DrawingElement, PullDirection?>.CreateAttached("Pull", null, propertyChanged: static (e, _, _) => Update(e));
    public static readonly BindableProperty<DrawingElement, bool> ScrollProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached("Scroll", false, propertyChanged: static (e, _, _) => Update(e));
    /// <summary>A released scroll gesture keeps scrolling and decelerates (default false).</summary>
    public static readonly BindableProperty<DrawingElement, bool> IsScrollInertiaEnabledProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached("IsScrollInertiaEnabled", false);

    public static bool GetPinch(DrawingElement e) => e.GetValue(PinchProperty);
    public static void SetPinch(DrawingElement e, bool value) => e.SetValue(PinchProperty, value);
    public static SwipeAxes GetSwipeAxes(DrawingElement e) => e.GetValue(SwipeAxesProperty);
    public static void SetSwipeAxes(DrawingElement e, SwipeAxes value) => e.SetValue(SwipeAxesProperty, value);
    public static double GetSwipeThreshold(DrawingElement e) => e.GetValue(SwipeThresholdProperty);
    public static void SetSwipeThreshold(DrawingElement e, double value) => e.SetValue(SwipeThresholdProperty, value);
    public static bool GetSwipeMouseEnabled(DrawingElement e) => e.GetValue(SwipeMouseEnabledProperty);
    public static void SetSwipeMouseEnabled(DrawingElement e, bool value) => e.SetValue(SwipeMouseEnabledProperty, value);
    public static PullDirection? GetPull(DrawingElement e) => e.GetValue(PullProperty);
    public static void SetPull(DrawingElement e, PullDirection? value) => e.SetValue(PullProperty, value);
    public static bool GetScroll(DrawingElement e) => e.GetValue(ScrollProperty);
    public static void SetScroll(DrawingElement e, bool value) => e.SetValue(ScrollProperty, value);
    public static bool GetIsScrollInertiaEnabled(DrawingElement e) => e.GetValue(IsScrollInertiaEnabledProperty);
    public static void SetIsScrollInertiaEnabled(DrawingElement e, bool value) => e.SetValue(IsScrollInertiaEnabledProperty, value);

    private static readonly ConditionalWeakTable<DrawingElement, Tracker> Trackers = new();

    private static void Update(DrawingElement element)
    {
        var wanted = GetPinch(element) || GetSwipeAxes(element) != SwipeAxes.None || GetPull(element) is not null || GetScroll(element);
        if (Trackers.TryGetValue(element, out var tracker))
        {
            if (wanted) tracker.RefreshPinch();
            else { tracker.Dispose(); Trackers.Remove(element); }
        }
        else if (wanted && !element.IsDisposed) Trackers.Add(element, new Tracker(element));
    }

    private sealed class Tracker : IDisposable
    {
        private const double StartDistance = 4;
        private readonly DrawingElement _element;
        private readonly IDisposable[] _handlers;
        private DrawingGestureRecognizer? _pinch;
        private double _pinchScale = 1; private bool _pinching;
        private int? _pointer; private Point _start, _last;
        private bool _swiping, _pulling, _scrolling;
        private Point _velocity; private long _lastStamp; private IDisposable? _inertia;
        private const double InertiaStartSpeed = 50, InertiaRestSpeed = 20, InertiaDecay = 4;

        public Tracker(DrawingElement element)
        {
            _element = element;
            _handlers = new[]
            {
                DrawingTree.AddHandler(element, DrawingInputRoutedEvents.PointerPressed, Pressed, handledEventsToo: true),
                DrawingTree.AddHandler(element, DrawingInputRoutedEvents.PointerMoved, Moved, handledEventsToo: true),
                DrawingTree.AddHandler(element, DrawingInputRoutedEvents.PointerReleased,
                    (_, e) => { if (!e.Pointer.IsSecondaryMouseButton) End(e.Pointer.PointerId); }, handledEventsToo: true),
                DrawingTree.AddHandler(element, DrawingInputRoutedEvents.PointerCancelled, (_, e) => End(e.Pointer.PointerId), handledEventsToo: true),
            };
            element.Disposed += (_, _) => Dispose();
            RefreshPinch();
        }

        public void RefreshPinch()
        {
            if (GetPinch(_element) == (_pinch is not null) || _element.IsDisposed) return;
            if (_pinch is { } old) { old.Dispose(); _pinch = null; EndPinch(); return; }
            _pinch = new DrawingGestureRecognizer(_element);
            _pinch.Gesture += (_, g) =>
            {
                if (g.Phase == DrawingGesturePhase.Updated && g.Contacts >= 2)
                {
                    _pinching = true; _pinchScale *= g.Scale;
                    var args = new PinchEventArgs(_pinchScale, g.Center);
                    _element.RaiseGesture(args); g.Handled |= args.Handled;
                }
                else if (g.Contacts < 2 || g.Phase is DrawingGesturePhase.Completed or DrawingGesturePhase.Cancelled) EndPinch();
            };
        }
        private void EndPinch()
        {
            if (!_pinching) { _pinchScale = 1; return; }
            _pinching = false; _pinchScale = 1; _element.RaisePinchEnded();
        }

        private void Pressed(object? sender, DrawingRoutedPointerEventArgs e)
        {
            if (e.Pointer.IsSecondaryMouseButton) return;
            StopInertia();
            if (_pointer is not null || e.GetPosition(_element) is not { } point) return;
            _pointer = e.Pointer.PointerId ?? 0; _start = _last = point;
            _velocity = default; _lastStamp = MxuiApplication.Timestamp();
            _swiping = _pulling = _scrolling = false;
            _mouse = e.Pointer.Device == PointerDeviceType.Mouse;
        }
        private bool _mouse;

        private void Moved(object? sender, DrawingRoutedPointerEventArgs e)
        {
            if (_pointer != (e.Pointer.PointerId ?? 0) || _pointer is null || e.GetPosition(_element) is not { } point) return;
            var total = new Point(point.X - _start.X, point.Y - _start.Y);
            var step = new Point(point.X - _last.X, point.Y - _last.Y);
            _last = point;
            var now = MxuiApplication.Timestamp();
            var seconds = (now - _lastStamp) / (double)System.Diagnostics.Stopwatch.Frequency; _lastStamp = now;
            // Scroll velocity (opposite to the pointer), smoothed over the last moves.
            if (seconds > 0) _velocity = new Point(-step.X / seconds * .6 + _velocity.X * .4, -step.Y / seconds * .6 + _velocity.Y * .4);
            var moved = Math.Abs(total.X) > StartDistance || Math.Abs(total.Y) > StartDistance;
            if (!moved) return;

            if (GetScroll(_element))
            {
                _scrolling = true;
                var args = new ScrollGestureEventArgs(new Point(-step.X, -step.Y)); _element.RaiseGesture(args); e.Handled |= args.Handled;
            }
            var axes = GetSwipeAxes(_element);
            if (axes != SwipeAxes.None && (!_mouse || GetSwipeMouseEnabled(_element)))
            {
                var horizontal = Math.Abs(total.X) >= Math.Abs(total.Y);
                var allowed = horizontal ? (axes & SwipeAxes.Horizontal) != 0 : (axes & SwipeAxes.Vertical) != 0;
                if (allowed && (_swiping || Math.Abs(horizontal ? total.X : total.Y) >= Math.Max(StartDistance, GetSwipeThreshold(_element))))
                {
                    _swiping = true;
                    var direction = horizontal ? (total.X < 0 ? SwipeDirection.Left : SwipeDirection.Right) : (total.Y < 0 ? SwipeDirection.Up : SwipeDirection.Down);
                    var args = new SwipeGestureEventArgs(step, direction); _element.RaiseGesture(args); e.Handled |= args.Handled;
                }
            }
            if (GetPull(_element) is { } pull)
            {
                var distance = pull switch
                {
                    PullDirection.TopToBottom => total.Y, PullDirection.BottomToTop => -total.Y,
                    PullDirection.LeftToRight => total.X, _ => -total.X,
                };
                if (distance > 0 || _pulling)
                {
                    _pulling = true;
                    var d = Math.Max(0, distance);
                    var delta = pull is PullDirection.TopToBottom or PullDirection.BottomToTop ? new Point(0, d) : new Point(d, 0);
                    var args = new PullGestureEventArgs(delta, pull); _element.RaiseGesture(args); e.Handled |= args.Handled;
                }
            }
        }

        private void End(int? pointerId)
        {
            if (_pointer is null || _pointer != (pointerId ?? 0)) return;
            _pointer = null;
            if (_scrolling && !StartInertia()) _element.RaiseScrollGestureEnded();
            if (_swiping) _element.RaiseSwipeGestureEnded();
            if (_pulling && GetPull(_element) is { } pull) _element.RaisePullGestureEnded(pull);
            _swiping = _pulling = _scrolling = false;
        }

        private bool StartInertia()
        {
            if (!GetIsScrollInertiaEnabled(_element) || _element.IsDisposed || Math.Sqrt(_velocity.X * _velocity.X + _velocity.Y * _velocity.Y) < InertiaStartSpeed ||
                _element.VisualRoot is not IDrawingFrameClock clock) return false;
            _element.RaiseScrollGestureInertiaStarting(new ScrollGestureInertiaStartingEventArgs(_velocity));
            var velocity = _velocity;
            _inertia = clock.SubscribeFrames(_element, delta =>
            {
                var seconds = Math.Min(delta.TotalSeconds, .1);
                var decay = Math.Exp(-InertiaDecay * seconds);
                velocity = new Point(velocity.X * decay, velocity.Y * decay);
                if (Math.Sqrt(velocity.X * velocity.X + velocity.Y * velocity.Y) < InertiaRestSpeed || _element.IsDisposed) { FinishInertia(); return false; }
                _element.RaiseGesture(new ScrollGestureEventArgs(new Point(velocity.X * seconds, velocity.Y * seconds)));
                return true;
            }, FinishInertia, DrawingFrameOptions.CancelWhenHidden);
            if (_inertia is null) return false;
            return true;
        }
        private void FinishInertia() { if (_inertia is null) return; _inertia = null; _element.RaiseScrollGestureEnded(); }
        private void StopInertia() { var frames = _inertia; if (frames is null) return; FinishInertia(); frames.Dispose(); }

        public void Dispose()
        {
            StopInertia();
            foreach (var handler in _handlers) handler.Dispose();
            _pinch?.Dispose(); _pinch = null;
        }
    }
}
