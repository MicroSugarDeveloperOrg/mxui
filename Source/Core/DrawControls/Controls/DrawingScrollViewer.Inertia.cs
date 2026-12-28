using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingScrollViewer
{
    public static readonly BindableProperty<DrawingElement, bool> IsInertiaEnabledProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingScrollViewer), nameof(IsInertiaEnabled), true,
            propertyChanged: static (element, _, value) => { if (element is DrawingScrollViewer viewer) { if (!value) viewer.StopInertia(); } else OwnerSettingChanged(element); });
    public static readonly BindableProperty<DrawingScrollViewer, double> InertiaFrictionProperty =
        BindableProperty<DrawingScrollViewer, double>.Create(nameof(InertiaFriction), 8d,
            validateValue: static (_, value) => value > 0 && !double.IsNaN(value) && !double.IsInfinity(value));
    public bool IsInertiaEnabled { get => GetValue(IsInertiaEnabledProperty); set => SetValue(IsInertiaEnabledProperty, value); }
    public double InertiaFriction { get => GetValue(InertiaFrictionProperty); set => SetValue(InertiaFrictionProperty, value); }
    /// <summary>Optional snap spacing in DIP. Zero on an axis preserves free inertia.
    /// Can be supplied by a third-party style; never changes the renderer selection.</summary>
    public static readonly BindableProperty<DrawingScrollViewer, Point> SnapIntervalProperty =
        BindableProperty<DrawingScrollViewer, Point>.Create(nameof(SnapInterval), default,
            validateValue: static (_, value) => value.X >= 0 && value.Y >= 0 && value.X <= 1e9 && value.Y <= 1e9,
            propertyChanged: static (viewer, _, _) => viewer.StopInertia());
    public Point SnapInterval { get => GetValue(SnapIntervalProperty); set => SetValue(SnapIntervalProperty, value); }
    public static readonly BindableProperty<DrawingScrollViewer, SpringParameters?> SnapSpringProperty =
        BindableProperty<DrawingScrollViewer, SpringParameters?>.Create(nameof(SnapSpring), null,
            propertyChanged: static (viewer, _, _) => viewer.StopInertia());
    public SpringParameters? SnapSpring { get => GetValue(SnapSpringProperty); set => SetValue(SnapSpringProperty, value); }
    private InteractionMotion? _horizontalMotion, _verticalMotion;
    private IDrawingFrameClock? _motionClock;
    private IDisposable? _motionFrames;
    private Point _velocity;
    private double _motionStamp;
    private bool _advancingInertia;
    public bool IsInertiaActive => _motionFrames is not null || _independentScroll is not null;
    private static double PointerTime(PointerEventArgs e) => (e.Timestamp ?? MxuiApplication.Timestamp() * 1000d / System.Diagnostics.Stopwatch.Frequency) / 1000;
    private void StartInertia(bool continuing = false)
    {
        if (IsSnapping && IsInputEnabled && (!IsMotionEnabled || VisualRoot is not IDrawingFrameClock)) { SnapNow(); return; }
        if (!IsInertiaEnabled || !IsMotionEnabled || !IsInputEnabled || VisualRoot is not IDrawingFrameClock clock ||
            !continuing && Math.Abs(_velocity.X) + Math.Abs(_velocity.Y) < 20 && SnapInterval.X == 0 && SnapInterval.Y == 0 && !IsSnapping) return;
        _horizontalMotion = Motion(HorizontalOffset, ScrollableWidth, _velocity.X, SnapInterval.X, SnapSelector(true));
        _verticalMotion = Motion(VerticalOffset, ScrollableExtent, _velocity.Y, SnapInterval.Y, SnapSelector(false));
        if (!_horizontalMotion.IsActive && !_verticalMotion.IsActive) return;
        if (!continuing && DrawingComposition.GetAnimationMode(this) != DrawingAnimationMode.Shared && TryStartIndependentInertia()) return;
        if (DrawingComposition.GetAnimationMode(this) == DrawingAnimationMode.IndependentRequired) { StopInertia(); return; }
        _motionClock = clock;
        IDisposable? frames;
        try { frames = clock.SubscribeFrames(this, AdvanceInertia, StopInertia,
            DrawingFrameOptions.CancelOnFocusLost | DrawingFrameOptions.CancelWhenHidden); }
        catch { StopInertia(); throw; }
        if (!ReferenceEquals(_motionClock, clock)) { frames?.Dispose(); return; }
        _motionFrames = frames;
        if (_motionFrames is null) StopInertia();
    }
    private InteractionMotion Motion(double position, double maximum, double velocity, double snap, Func<double, double, double, double>? snapTarget)
    {
        var motion = new InteractionMotion(position, 0, maximum, InertiaFriction, snap, SnapSpring, snapTarget);
        motion.BeginDrag(); motion.DragTo(position, velocity); motion.Release(IsInertiaEnabled); return motion;
    }
    public void StopInertia()
    {
        StopIndependentScroll();
        var frames = _motionFrames; _motionFrames = null; _motionClock = null;
        _velocity = default; _wheelSnapTarget = null;
        _horizontalMotion = _verticalMotion = null;
        frames?.Dispose();
    }
    internal bool AdvanceInertia(TimeSpan delta)
    {
        if (!IsInertiaActive || !IsInertiaEnabled || !IsMotionEnabled || !IsVisible || !IsInputEnabled || IsDisposed || !ReferenceEquals(VisualRoot, _motionClock))
        { StopInertia(); return false; }
        // Analytic advancement consumes the actual display interval. A delayed UI frame
        // must not lengthen inertia by discarding all time beyond an arbitrary 50 ms.
        var x = _horizontalMotion!; var y = _verticalMotion!;
        x.Advance(delta); y.Advance(delta);
        _advancingInertia = true;
        try { ScrollTo(x.Position, y.Position); }
        finally { _advancingInertia = false; }
        if (HorizontalOffset != x.Position || VerticalOffset != y.Position || !x.IsActive && !y.IsActive) StopInertia();
        return IsInertiaActive;
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { CancelPendingViewport(); CancelViewportFocusReveal(); StopInertia(); _touch = null; _panning = false; base.OnVisualRootChanged(e); }
    protected override void OnReleaseDrawingResources()
    { StopInertia(); base.OnReleaseDrawingResources(); }
    protected override void OnEffectiveInputStateChanged()
    { if (!IsInputEnabled) { CancelPendingViewport(); StopInertia(); _touch = null; _panning = false; } base.OnEffectiveInputStateChanged(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == IsVisibleProperty && newValue is false || (property == IsReducedMotionPreferredProperty || property == AreAnimationsEnabledProperty) && !IsMotionEnabled)
        { CancelPendingViewport(); StopInertia(); _touch = null; _panning = false; }
    }
}
