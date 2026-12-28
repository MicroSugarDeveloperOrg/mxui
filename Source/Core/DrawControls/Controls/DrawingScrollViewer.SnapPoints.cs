using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard ScrollViewer snap points and scroll chaining.
// Horizontal / VerticalSnapPointsType (None by default: unchanged behaviour, nothing queried) make touch releases and
// wheel steps come to rest on the snap points of the content: the content itself or an items control's panel when it
// implements IDrawingScrollSnapPointsInfo (StackPanel does). Points are aligned with the viewport per
// *SnapPointsAlignment (Near: start edges meet, Center: centers, Far: end edges). Mandatory rests on the point nearest
// to where the motion would stop; MandatorySingle moves at most one point per gesture or wheel step. A release rides
// the existing spring (SnapSpring) and the wheel animates to the point the same way when motion is enabled.
// IsScrollChainingEnabled = false keeps wheel and touch panning inside a scrollable viewer at its edges instead of
// handing them to an enclosing viewer.
public partial class DrawingScrollViewer
{
    public static readonly BindableProperty<DrawingElement, SnapPointsType> HorizontalSnapPointsTypeProperty =
        BindableProperty<DrawingElement, SnapPointsType>.CreateAttached(typeof(DrawingScrollViewer), nameof(HorizontalSnapPointsType), SnapPointsType.None,
            validateValue: static (_, v) => v is SnapPointsType.None or SnapPointsType.Mandatory or SnapPointsType.MandatorySingle,
            propertyChanged: static (element, _, _) => OwnerSettingChanged(element));
    public static readonly BindableProperty<DrawingElement, SnapPointsType> VerticalSnapPointsTypeProperty =
        BindableProperty<DrawingElement, SnapPointsType>.CreateAttached(typeof(DrawingScrollViewer), nameof(VerticalSnapPointsType), SnapPointsType.None,
            validateValue: static (_, v) => v is SnapPointsType.None or SnapPointsType.Mandatory or SnapPointsType.MandatorySingle,
            propertyChanged: static (element, _, _) => OwnerSettingChanged(element));
    public static readonly BindableProperty<DrawingElement, SnapPointsAlignment> HorizontalSnapPointsAlignmentProperty =
        BindableProperty<DrawingElement, SnapPointsAlignment>.CreateAttached(typeof(DrawingScrollViewer), nameof(HorizontalSnapPointsAlignment), SnapPointsAlignment.Near,
            validateValue: static (_, v) => v is SnapPointsAlignment.Near or SnapPointsAlignment.Center or SnapPointsAlignment.Far,
            propertyChanged: static (element, _, _) => OwnerSettingChanged(element));
    public static readonly BindableProperty<DrawingElement, SnapPointsAlignment> VerticalSnapPointsAlignmentProperty =
        BindableProperty<DrawingElement, SnapPointsAlignment>.CreateAttached(typeof(DrawingScrollViewer), nameof(VerticalSnapPointsAlignment), SnapPointsAlignment.Near,
            validateValue: static (_, v) => v is SnapPointsAlignment.Near or SnapPointsAlignment.Center or SnapPointsAlignment.Far,
            propertyChanged: static (element, _, _) => OwnerSettingChanged(element));
    public static readonly BindableProperty<DrawingElement, bool> IsScrollChainingEnabledProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingScrollViewer), nameof(IsScrollChainingEnabled), true,
            propertyChanged: static (element, _, _) => OwnerSettingChanged(element));
    public SnapPointsType HorizontalSnapPointsType { get => GetValue(HorizontalSnapPointsTypeProperty); set => SetValue(HorizontalSnapPointsTypeProperty, value); }
    public SnapPointsType VerticalSnapPointsType { get => GetValue(VerticalSnapPointsTypeProperty); set => SetValue(VerticalSnapPointsTypeProperty, value); }
    public SnapPointsAlignment HorizontalSnapPointsAlignment { get => GetValue(HorizontalSnapPointsAlignmentProperty); set => SetValue(HorizontalSnapPointsAlignmentProperty, value); }
    public SnapPointsAlignment VerticalSnapPointsAlignment { get => GetValue(VerticalSnapPointsAlignmentProperty); set => SetValue(VerticalSnapPointsAlignmentProperty, value); }
    /// <summary>At its edges, wheel and touch panning continue in an enclosing scroll viewer (default true).</summary>
    public bool IsScrollChainingEnabled { get => GetValue(IsScrollChainingEnabledProperty); set => SetValue(IsScrollChainingEnabledProperty, value); }

    private bool IsSnapping => HorizontalSnapPointsType != SnapPointsType.None || VerticalSnapPointsType != SnapPointsType.None;

    /// <summary>The snap point source and its position in content coordinates.</summary>
    private (IDrawingScrollSnapPointsInfo Info, Point Origin)? SnapSource()
    {
        var source = _content is IDrawingScrollSnapPointsInfo direct ? direct :
            (_content as DrawingItemsControl ?? _items as DrawingItemsControl)?.ItemsPanelRoot as IDrawingScrollSnapPointsInfo;
        if (source is not IDrawingElement element) return null;
        var root = _content ?? _items;
        double x = 0, y = 0;
        for (IDrawingElement? node = element; node is not null && !ReferenceEquals(node, root); node = node.VisualParent)
        { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
        return (source, new Point(x, y));
    }

    /// <summary>Where a motion on one axis comes to rest: the snap offset per the axis's type, or NaN without points.</summary>
    private double SnapTarget(bool horizontal, SnapPointsType type, double position, double projected, double direction)
    {
        if (type == SnapPointsType.None || SnapSource() is not var (info, origin)) return double.NaN;
        var orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical;
        var alignment = horizontal ? HorizontalSnapPointsAlignment : VerticalSnapPointsAlignment;
        var viewport = horizontal ? ViewportWidth : ViewportHeight;
        var maximum = horizontal ? ScrollableWidth : ScrollableExtent;
        // A point at content position p meets the viewport's matching edge at offset p - shift.
        var shift = (alignment switch { SnapPointsAlignment.Center => viewport / 2, SnapPointsAlignment.Far => viewport, _ => 0 }) - (horizontal ? origin.X : origin.Y);
        var offsets = new List<double>();
        if (horizontal ? info.AreHorizontalSnapPointsRegular : info.AreVerticalSnapPointsRegular)
        {
            var interval = info.GetRegularSnapPoints(orientation, alignment, out var first);
            if (!(interval > 0) || double.IsInfinity(interval)) return double.NaN;
            // Only the points around the start and the projected rest position matter.
            foreach (var near in new[] { position, projected })
            {
                var k = Math.Floor((near + shift - first) / interval);
                for (var i = k - 1; i <= k + 2; i++) offsets.Add(first + i * interval - shift);
            }
        }
        else foreach (var point in info.GetIrregularSnapPoints(orientation, alignment)) offsets.Add(point - shift);
        for (var i = offsets.Count - 1; i >= 0; i--)
            if (double.IsNaN(offsets[i]) || offsets[i] < -1e-6 || offsets[i] > maximum + 1e-6) offsets.RemoveAt(i);
        if (offsets.Count == 0) return double.NaN;
        offsets.Sort();
        if (type == SnapPointsType.MandatorySingle)
        {
            // One point per gesture: the neighbour of the start position in the direction of travel.
            const double tolerance = .5;
            if (direction > 0) { foreach (var offset in offsets) if (offset > position + tolerance) return offset; return offsets[offsets.Count - 1]; }
            if (direction < 0) { for (var i = offsets.Count - 1; i >= 0; i--) if (offsets[i] < position - tolerance) return offsets[i]; return offsets[0]; }
            projected = position;
        }
        var best = offsets[0];
        foreach (var offset in offsets) if (Math.Abs(offset - projected) < Math.Abs(best - projected)) best = offset;
        return best;
    }

    private Func<double, double, double, double>? SnapSelector(bool horizontal)
    {
        var type = horizontal ? HorizontalSnapPointsType : VerticalSnapPointsType;
        if (type == SnapPointsType.None || SnapSource() is null) return null;
        var start = horizontal ? HorizontalOffset : VerticalOffset;
        // MandatorySingle steps from where the gesture started, not from where the finger lifted.
        var origin = type == SnapPointsType.MandatorySingle ? _gestureStart is { } gesture ? horizontal ? gesture.X : gesture.Y : start : start;
        return (position, projected, velocity) =>
            SnapTarget(horizontal, type, type == SnapPointsType.MandatorySingle ? origin : position, projected,
                type == SnapPointsType.MandatorySingle ? Math.Sign(projected - origin) : velocity);
    }

    private Point? _gestureStart;

    /// <summary>A wheel step on a snapping axis: the next snap target (from the pending target while one animates).</summary>
    private bool TryWheelSnap(double horizontalDelta, double verticalDelta)
    {
        if (!IsSnapping) return false;
        var x = _wheelSnapTarget?.X ?? HorizontalOffset; var y = _wheelSnapTarget?.Y ?? VerticalOffset;
        var targetX = WheelTarget(true, x, horizontalDelta); var targetY = WheelTarget(false, y, verticalDelta);
        if (double.IsNaN(targetX) && double.IsNaN(targetY)) return false;
        AnimateSnapTo(double.IsNaN(targetX) ? x : targetX, double.IsNaN(targetY) ? y : targetY);
        return true;
    }
    /// <summary>Mandatory: the point nearest to the wheel's destination, but at least the neighbouring point (a small
    /// touchpad delta still moves); MandatorySingle: the neighbouring point. NaN when the axis does not snap.</summary>
    private double WheelTarget(bool horizontal, double position, double delta)
    {
        var type = horizontal ? HorizontalSnapPointsType : VerticalSnapPointsType;
        if (delta == 0 || type == SnapPointsType.None) return double.NaN;
        var direction = Math.Sign(delta);
        var step = SnapTarget(horizontal, SnapPointsType.MandatorySingle, position, position, direction);
        if (type == SnapPointsType.MandatorySingle || double.IsNaN(step)) return step;
        var destination = Math.Max(0, Math.Min(horizontal ? ScrollableWidth : ScrollableExtent, position + delta));
        var nearest = SnapTarget(horizontal, SnapPointsType.Mandatory, position, destination, direction);
        return double.IsNaN(nearest) || (nearest - position) * direction < (step - position) * direction ? step : nearest;
    }

    private Point? _wheelSnapTarget;
    private void AnimateSnapTo(double x, double y)
    {
        StopInertia();
        if (!IsMotionEnabled || VisualRoot is not IDrawingFrameClock clock) { ScrollFromInput(x, y); return; }
        _horizontalMotion = new InteractionMotion(HorizontalOffset, 0, Math.Max(HorizontalOffset, ScrollableWidth), InertiaFriction, 0, SnapSpring);
        _verticalMotion = new InteractionMotion(VerticalOffset, 0, Math.Max(VerticalOffset, ScrollableExtent), InertiaFriction, 0, SnapSpring);
        _horizontalMotion.SpringTo(x); _verticalMotion.SpringTo(y);
        if (!_horizontalMotion.IsActive && !_verticalMotion.IsActive) { ScrollFromInput(x, y); _horizontalMotion = _verticalMotion = null; return; }
        _wheelSnapTarget = new Point(x, y);
        _motionClock = clock;
        _motionFrames = clock.SubscribeFrames(this, AdvanceInertia, StopInertia, DrawingFrameOptions.CancelOnFocusLost | DrawingFrameOptions.CancelWhenHidden);
        if (_motionFrames is null) { StopInertia(); ScrollFromInput(x, y); }
    }

    /// <summary>Whether this viewer keeps an input step at its edge instead of chaining it to an enclosing viewer.</summary>
    private bool KeepsUnchainedInput(bool horizontal, bool vertical)
        => !IsScrollChainingEnabled && (horizontal && ScrollableWidth > 0 || vertical && ScrollableExtent > 0);
}

// Without animation (reduced motion, no frame clock) a release still comes to rest on a snap point, immediately.
public partial class DrawingScrollViewer
{
    private void SnapNow()
    {
        double Rest(bool horizontal, double position, double velocity)
        {
            if (SnapSelector(horizontal) is not { } selector) return position;
            var projected = IsInertiaEnabled ? position + velocity / InertiaFriction : position;
            var target = selector(position, Math.Max(0, Math.Min(horizontal ? ScrollableWidth : ScrollableExtent, projected)), IsInertiaEnabled ? velocity : 0);
            return double.IsNaN(target) ? position : target;
        }
        var x = Rest(true, HorizontalOffset, _velocity.X); var y = Rest(false, VerticalOffset, _velocity.Y);
        _velocity = default;
        if (x != HorizontalOffset || y != VerticalOffset) ScrollFromInput(x, y);
    }
}
