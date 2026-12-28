namespace MicroSugar.Mxui.DrawControls;

// Standard gesture events, raised when the matching DrawingGestures recognizer is enabled on this element.
public abstract partial class DrawingElement
{
    public event EventHandler<PinchEventArgs>? Pinch;
    public event EventHandler? PinchEnded;
    public event EventHandler<SwipeGestureEventArgs>? SwipeGesture;
    public event EventHandler? SwipeGestureEnded;
    public event EventHandler<PullGestureEventArgs>? PullGesture;
    public event EventHandler<PullDirection>? PullGestureEnded;
    public event EventHandler<ScrollGestureEventArgs>? ScrollGesture;
    public event EventHandler? ScrollGestureEnded;
    /// <summary>A released scroll gesture continues with inertia (DrawingGestures.IsScrollInertiaEnabled).</summary>
    public event EventHandler<ScrollGestureInertiaStartingEventArgs>? ScrollGestureInertiaStarting;

    internal void RaiseGesture(PinchEventArgs e) => Pinch?.Invoke(this, e);
    internal void RaiseGesture(SwipeGestureEventArgs e) => SwipeGesture?.Invoke(this, e);
    internal void RaiseGesture(PullGestureEventArgs e) => PullGesture?.Invoke(this, e);
    internal void RaiseGesture(ScrollGestureEventArgs e) => ScrollGesture?.Invoke(this, e);
    internal void RaisePinchEnded() => PinchEnded?.Invoke(this, EventArgs.Empty);
    internal void RaiseSwipeGestureEnded() => SwipeGestureEnded?.Invoke(this, EventArgs.Empty);
    internal void RaisePullGestureEnded(PullDirection direction) => PullGestureEnded?.Invoke(this, direction);
    internal void RaiseScrollGestureEnded() => ScrollGestureEnded?.Invoke(this, EventArgs.Empty);
    internal void RaiseScrollGestureInertiaStarting(ScrollGestureInertiaStartingEventArgs e) => ScrollGestureInertiaStarting?.Invoke(this, e);
}
