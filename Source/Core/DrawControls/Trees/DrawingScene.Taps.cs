using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

// Tap recognition: a primary press and release on the same element, moving less than the slop (4 px mouse, 10 px
// touch/pen), raises Tapped; a second tap on that element within 500 ms and the slop raises DoubleTapped too.
// A right-button press raises RightTapped before the context menu.
public sealed partial class DrawingScene
{
    // Weak: the scene must not keep a tapped (possibly retired) page alive.
    private readonly record struct TapPress(WeakReference<IDrawingElement> Target, Point Point, long Time, double? Timestamp);
    private readonly Dictionary<int, TapPress> _tapPresses = new();
    internal const double ContactPanThreshold = 8;
    private (WeakReference<IDrawingElement> Target, Point Point, long Time)? _lastTap;
    private static double TapSlop(PointerEventArgs e) => e.Device == PointerDeviceType.Mouse ? 4 : 10;
    private static long Now => MxuiApplication.Timestamp();
    private static double Milliseconds(long from, long to) => (to - from) * 1000d / System.Diagnostics.Stopwatch.Frequency;

    private void TrackTapPress(IDrawingElement target, PointerEventArgs e)
    {
        if (e.X is double x && e.Y is double y)
            _tapPresses[e.PointerId ?? 0] = new(new WeakReference<IDrawingElement>(target), new Point(x, y), Now, e.Timestamp);
    }

    private static bool IsScrollingInertiaActive(IDrawingElement target)
    {
        for (var node = target; node is not null; node = node.VisualParent)
            if (node is IDrawingScrollInteraction { IsInertiaActive: true }) return true;
        return false;
    }

    private void TrackContactTapMovement(int pointerId, PointerEventArgs pointer)
    {
        if (DrawingInputRoutedEvents.IsContactPointer(pointer.Device) &&
            _captures.TryGetValue(pointerId, out var capture) && !capture.SuppressContactTap &&
            _tapPresses.TryGetValue(pointerId, out var press) &&
            pointer.X is double x && pointer.Y is double y && CrossedContactPanThreshold(press.Point, x, y))
            capture.SuppressContactTap = true;
    }

    private static bool CrossedContactPanThreshold(Point start, double x, double y)
        => Math.Abs(x - start.X) + Math.Abs(y - start.Y) >= ContactPanThreshold;

    private void CompleteTap(IDrawingElement target, PointerEventArgs e, bool dragRelease,
        TapPress? tapPress, bool suppressContactTap)
    {
        if (dragRelease || tapPress is not { } press ||
            !(press.Target.TryGetTarget(out var pressed) && ReferenceEquals(pressed, target)) ||
            e.X is not double x || e.Y is not double y || !CanUsePointerTarget(target)) return;
        var slop = TapSlop(e);
        if (Math.Abs(x - press.Point.X) > slop || Math.Abs(y - press.Point.Y) > slop) return;
        var now = Now;
        DrawingInputRoutedEvents.RaisePointer(target, DrawingInputRoutedEvents.Tapped, Local(e, target));
        if (!CanUsePointerTarget(target)) return;
        if (_lastTap is { } last && last.Target.TryGetTarget(out var previous) && ReferenceEquals(previous, target) && Milliseconds(last.Time, now) <= 500 &&
            Math.Abs(x - last.Point.X) <= slop && Math.Abs(y - last.Point.Y) <= slop)
        {
            _lastTap = null;
            DrawingInputRoutedEvents.RaisePointer(target, DrawingInputRoutedEvents.DoubleTapped, Local(e, target));
        }
        else _lastTap = (new WeakReference<IDrawingElement>(target), new Point(x, y), now);

        if (suppressContactTap || !DrawingInputRoutedEvents.IsContactPointer(e.Device) ||
            CrossedContactPanThreshold(press.Point, x, y) || !CanUsePointerTarget(target)) return;
        var nativeElapsed = e.Timestamp - press.Timestamp;
        var elapsed = nativeElapsed is >= 0 and < double.PositiveInfinity
            ? nativeElapsed.Value : Milliseconds(press.Time, now);
        if (elapsed < HoldDelaySeconds * 1000)
            DrawingInputRoutedEvents.RaisePointer(target, DrawingInputRoutedEvents.ContactTapped, Local(e, target));
    }

    private void RaiseRightTapped(PointerEventArgs e)
    {
        if (Target(e) is { } target && CanUsePointerTarget(target))
            DrawingInputRoutedEvents.RaisePointer(target, DrawingInputRoutedEvents.RightTapped, Local(e, target));
    }
}
