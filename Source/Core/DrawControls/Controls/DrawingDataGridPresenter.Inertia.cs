using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

// Touch pan inertia (DataGrid.IsScrollInertiaEnabled): the release velocity continues on the scene frame clock with
// the same friction model as ScrollViewer, and any new press, wheel or teardown stops it.
public partial class DrawingDataGridPresenter
{
    private Point _touchVelocity;
    private double _touchStamp;
    private InteractionMotion? _inertiaX, _inertiaY;
    private IDisposable? _inertiaFrames;
    private IDrawingFrameClock? _inertiaClock;
    internal bool IsTouchInertiaActive => _inertiaFrames is not null;

    private static double PointerSeconds(PointerEventArgs e) => (e.Timestamp ?? MxuiApplication.Timestamp() * 1000d / System.Diagnostics.Stopwatch.Frequency) / 1000;

    private void TrackTouchVelocity(PointerEventArgs pointer, double dx, double dy, bool reset)
    {
        var now = PointerSeconds(pointer);
        if (reset) { _touchVelocity = default; _touchStamp = now; return; }
        var elapsed = now - _touchStamp; _touchStamp = now;
        if (elapsed <= 0 || elapsed > .1) { _touchVelocity = default; return; }
        // Smooth over the last few moves so one jittery sample does not decide the fling.
        _touchVelocity = new(_touchVelocity.X * .2 + dx / elapsed * .8, _touchVelocity.Y * .2 + dy / elapsed * .8);
    }

    private void StartTouchInertia(PointerEventArgs release)
    {
        StopTouchInertia();
        if (PointerSeconds(release) - _touchStamp > .1) _touchVelocity = default;
        if (_owner is not { IsDisposed: false, IsScrollInertiaEnabled: true } owner || !IsMotionEnabled || !IsInputEnabled ||
            VisualRoot is not IDrawingFrameClock clock || Math.Abs(_touchVelocity.X) + Math.Abs(_touchVelocity.Y) < 20) return;
        _inertiaX = Motion(HorizontalOffset, MaximumHorizontalOffset, _touchVelocity.X);
        _inertiaY = Motion(VerticalOffset, MaximumVerticalOffset(owner), _touchVelocity.Y);
        if (!_inertiaX.IsActive && !_inertiaY.IsActive) { _inertiaX = _inertiaY = null; return; }
        _inertiaClock = clock;
        _inertiaFrames = clock.SubscribeFrames(this, AdvanceTouchInertia, StopTouchInertia, DrawingFrameOptions.CancelOnFocusLost | DrawingFrameOptions.CancelWhenHidden);
        if (_inertiaFrames is null) StopTouchInertia();
        static InteractionMotion Motion(double position, double maximum, double velocity)
        {
            var motion = new InteractionMotion(Math.Min(position, maximum), 0, maximum);
            motion.BeginDrag(); motion.DragTo(Math.Min(position, maximum), velocity); motion.Release(true); return motion;
        }
    }

    private bool AdvanceTouchInertia(TimeSpan delta)
    {
        if (_inertiaX is not { } x || _inertiaY is not { } y || IsDisposed || !IsInputEnabled || !IsVisible || !ReferenceEquals(VisualRoot, _inertiaClock) ||
            _owner is not { IsDisposed: false, IsScrollInertiaEnabled: true }) { StopTouchInertia(); return false; }
        x.Advance(delta); y.Advance(delta);
        SetScrollOffset(Math.Max(0, x.Position), Math.Max(0, y.Position), deferVisual: true);
        if (!x.IsActive && !y.IsActive || HorizontalOffset != Math.Max(0, x.Position) || VerticalOffset != Math.Max(0, y.Position))
        { FlushPendingScroll(); StopTouchInertia(); return false; }
        return true;
    }

    internal void StopTouchInertia()
    {
        var frames = _inertiaFrames; _inertiaFrames = null; _inertiaClock = null; _inertiaX = _inertiaY = null;
        frames?.Dispose();
    }
}
