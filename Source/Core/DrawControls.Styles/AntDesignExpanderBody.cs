using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Clips the Expander body to the current reveal extent on the expansion axis.</summary>
public sealed class AntDesignExpanderBody : DrawingDecorator
{
    public static readonly BindableProperty<AntDesignExpanderBody, bool> IsExpandedProperty =
        BindableProperty<AntDesignExpanderBody, bool>.Create(nameof(IsExpanded), false);
    public static readonly BindableProperty<AntDesignExpanderBody, ExpandDirection> ExpandDirectionProperty =
        BindableProperty<AntDesignExpanderBody, ExpandDirection>.Create(nameof(ExpandDirection), ExpandDirection.Down,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<AntDesignExpanderBody, ExpanderTransitionEffect> TransitionEffectProperty =
        BindableProperty<AntDesignExpanderBody, ExpanderTransitionEffect>.Create(nameof(TransitionEffect), ExpanderTransitionEffect.None);
    public static readonly BindableProperty<AntDesignExpanderBody, TimeSpan> TransitionDurationProperty =
        BindableProperty<AntDesignExpanderBody, TimeSpan>.Create(nameof(TransitionDuration), TimeSpan.Zero);

    private static readonly BindableProperty<AntDesignExpanderBody, double> RevealProgress =
        BindableProperty<AntDesignExpanderBody, double>.Create(nameof(RevealProgress), 0d, options: BindablePropertyOptions.AffectsMeasure);
    private readonly object _appearance = new();
    private DrawingValueAnimationHandle? _animation;
    private Size _contentSize;

    public bool IsExpanded { get => GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }
    public ExpandDirection ExpandDirection { get => GetValue(ExpandDirectionProperty); set => SetValue(ExpandDirectionProperty, value); }
    public ExpanderTransitionEffect TransitionEffect { get => GetValue(TransitionEffectProperty); set => SetValue(TransitionEffectProperty, value); }
    public TimeSpan TransitionDuration { get => GetValue(TransitionDurationProperty); set => SetValue(TransitionDurationProperty, value); }
    public override bool IsInputEnabled => IsExpanded && base.IsInputEnabled;
    private bool IsHorizontal => ExpandDirection is ExpandDirection.Left or ExpandDirection.Right;

    public AntDesignExpanderBody()
    {
        UpdateVisibility();
        Unloaded += (_, _) => UpdateReveal(animate: false);
    }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == IsExpandedProperty)
            UpdateReveal(animate: true);
        else if (property == RevealProgress)
            UpdateVisibility();
        else if (property == TransitionEffectProperty || property == TransitionDurationProperty)
            UpdateReveal(animate: false);
    }

    private void UpdateReveal(bool animate)
    {
        if (IsDisposed) return;
        var from = GetValue(RevealProgress);
        var target = IsExpanded ? 1d : 0d;
        using var update = DrawingUpdates.Begin(this);
        StopAnimation();
        UpdateVisibility();
        if (animate && from != target && TransitionEffect == ExpanderTransitionEffect.Slide && TransitionDuration > TimeSpan.Zero &&
            IsMotionEnabled && VisualParent is { LayoutRect.Width: > 0 } && VisualRoot is DrawingScene scene)
        {
            _animation = scene.Animations.StartKeyframes(this, RevealProgress,
                new DrawingKeyframeTimeline<double>(
                    new[] { new DrawingKeyframe<double>(0, from), new DrawingKeyframe<double>(1, target) },
                    TransitionDuration, DrawingInterpolators.Double, easing: DrawingEasing.EaseInOut));
            if (_animation.IsCompleted || _animation.IsDisposed)
                StopAnimation();
            else
                _animation.Completed += AnimationCompleted;
        }
        SetValueFromProvider(RevealProgress, target, BindableValuePriority.ThemeTrigger, _appearance);
        SetValueFromProvider(IsHitTestVisibleProperty, IsExpanded, BindableValuePriority.ThemeTrigger, _appearance);
        UpdateVisibility();
    }

    private void UpdateVisibility() => SetValueFromProvider(IsVisibleProperty, IsExpanded || GetValue(RevealProgress) > 0,
        BindableValuePriority.ThemeTrigger, _appearance);

    private void AnimationCompleted(object? sender, EventArgs args)
    {
        if (ReferenceEquals(sender, _animation))
            StopAnimation();
    }

    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    {
        base.OnVisualRootChanged(e);
        if (e.OldRoot is not null)
            UpdateReveal(animate: false);
    }

    private void StopAnimation()
    {
        if (_animation is not { } animation) return;
        _animation = null;
        animation.Completed -= AnimationCompleted;
        animation.Dispose();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        _contentSize = base.MeasureOverride(constraint);
        var progress = GetValue(RevealProgress);
        return IsHorizontal ? new(_contentSize.Width * progress, _contentSize.Height) : new(_contentSize.Width, _contentSize.Height * progress);
    }

    protected override void ArrangeOverride(Size size)
    {
        if (Child is not { IsDisposed: false } child) return;
        var width = IsHorizontal ? Math.Max(size.Width, _contentSize.Width) : size.Width;
        var height = IsHorizontal ? size.Height : Math.Max(size.Height, _contentSize.Height);
        DrawingFlowLayout.ArrangePhysical(child, new Rect(
            ExpandDirection == ExpandDirection.Left ? size.Width - width : 0,
            ExpandDirection == ExpandDirection.Up ? size.Height - height : 0,
            width, height));
    }

    protected override void OnDispose()
    {
        StopAnimation();
        base.OnDispose();
    }
}
