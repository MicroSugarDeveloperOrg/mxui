using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Optional theme-owned sliding selection surface; selection and layout remain in the control library.</summary>
public sealed class AntDesignSegmentedIndicator : DrawingBorder
{
    private static readonly CubicBezierEasing SlideEasing = new(.645, .045, .355, 1);
    public static readonly BindableProperty<AntDesignSegmentedIndicator, bool> MotionEnabledProperty =
        BindableProperty<AntDesignSegmentedIndicator, bool>.Create(nameof(MotionEnabled), true,
            propertyChanged: static (part, _, value) => { if (!value) part.Stop(); });
    public bool MotionEnabled { get => GetValue(MotionEnabledProperty); set => SetValue(MotionEnabledProperty, value); }
    public bool IsAnimating => _motion is { IsDisposed: false, IsCompleted: false };
    private IDrawingSegmentedPresenter? _presenter;
    private Rect? _previous;
    private DrawingValueAnimationHandle? _motion;
    public AntDesignSegmentedIndicator() { Unloaded += (_, _) => { Stop(); _previous = null; }; }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    private void Connect()
    {
        var presenter = VisualRoot is not null ? VisualParent as IDrawingSegmentedPresenter : null;
        if (ReferenceEquals(presenter, _presenter)) return;
        if (_presenter is not null) _presenter.SelectedBoundsChanged -= Changed;
        Stop(); _presenter = presenter; _previous = presenter?.SelectedBounds;
        if (presenter is not null) presenter.SelectedBoundsChanged += Changed;
    }
    private void Changed(object? sender, EventArgs e)
    {
        var previous = _previous; var next = _presenter?.SelectedBounds; _previous = next;
        var transform = RenderTransform; Stop();
        if (previous is not { Width: > 0, Height: > 0 } from || next is not { Width: > 0, Height: > 0 } to ||
            !MotionEnabled || !IsMotionEnabled || !IsVisible || VisualRoot is not DrawingScene scene ||
            GetValueSource(RenderTransformProperty) is ValueSource.Local or ValueSource.Binding) return;
        var start = DrawingTransform.Translation(from.X - to.X, from.Y - to.Y).Concat(transform)
            .Concat(DrawingTransform.Scaling(from.Width / to.Width, from.Height / to.Height));
        var handle = scene.Animations.StartTransform(this, RenderTransformProperty,
            new DrawingTransformTimeline(start, RenderTransform, TimeSpan.FromMilliseconds(300), easingFunction: SlideEasing));
        if (handle.IsCompleted || handle.IsDisposed) { handle.Dispose(); return; }
        _motion = handle; handle.Completed += Completed;
    }
    private void Completed(object? sender, EventArgs e) => Stop();
    private void Stop() { var motion = _motion; _motion = null; if (motion is not null) { motion.Completed -= Completed; motion.Dispose(); } }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if ((property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty) && !IsMotionEnabled || property == IsVisibleProperty && !IsVisible) Stop();
    }
    protected override void OnDispose()
    { if (_presenter is not null) _presenter.SelectedBoundsChanged -= Changed; _presenter = null; Stop(); base.OnDispose(); }
}
