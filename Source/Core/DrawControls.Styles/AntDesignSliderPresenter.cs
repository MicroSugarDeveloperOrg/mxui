using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Ant Design hollow handle; hover growth never changes functional thumb travel.</summary>
public sealed class AntDesignSliderPresenter : DrawingRangePresenter
{
    public static readonly BindableProperty<AntDesignSliderPresenter, TimeSpan> MotionDurationProperty = BindableProperty<AntDesignSliderPresenter, TimeSpan>.Create(nameof(MotionDuration), TimeSpan.FromMilliseconds(200), validateValue: static (_, value) => value >= TimeSpan.Zero);
    public static readonly BindableProperty<AntDesignSliderPresenter, double> ActiveScaleProperty = Metric(nameof(ActiveScale), 1.2);
    public static readonly BindableProperty<AntDesignSliderPresenter, double> HandleBorderProperty = Metric(nameof(HandleBorder), 2);
    public static readonly BindableProperty<AntDesignSliderPresenter, double> ActiveBorderProperty = Metric(nameof(ActiveBorder), 2.5);
    private static BindableProperty<AntDesignSliderPresenter, double> Metric(string name, double value) => BindableProperty<AntDesignSliderPresenter, double>.Create(name, value, validateValue: static (_, number) => number >= 0 && !double.IsInfinity(number), options: BindablePropertyOptions.AffectsRender);
    public TimeSpan MotionDuration { get => GetValue(MotionDurationProperty); set => SetValue(MotionDurationProperty, value); }
    public double ActiveScale { get => GetValue(ActiveScaleProperty); set => SetValue(ActiveScaleProperty, value); }
    public double HandleBorder { get => GetValue(HandleBorderProperty); set => SetValue(HandleBorderProperty, value); }
    public double ActiveBorder { get => GetValue(ActiveBorderProperty); set => SetValue(ActiveBorderProperty, value); }
    public static readonly BindableProperty<AntDesignSliderPresenter, Brush?> HandleFillProperty = BindableProperty<AntDesignSliderPresenter, Brush?>.Create(nameof(HandleFill), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignSliderPresenter, bool> IsActiveProperty = BindableProperty<AntDesignSliderPresenter, bool>.Create(nameof(IsActive), false);
    public static readonly BindableProperty<AntDesignSliderPresenter, double> HandleScaleProperty = BindableProperty<AntDesignSliderPresenter, double>.Create(nameof(HandleScale), 1d, options: BindablePropertyOptions.AffectsRender);
    public Brush? HandleFill { get => GetValue(HandleFillProperty); set => SetValue(HandleFillProperty, value); }
    public bool IsActive { get => GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }
    public double HandleScale { get => GetValue(HandleScaleProperty); set => SetValue(HandleScaleProperty, value); }
    private readonly object _appearance = new();
    private DrawingValueAnimationHandle? _motion;
    public AntDesignSliderPresenter()
    {
        SetDynamicResource(MotionDurationProperty, AntDesignComponentTokens.SliderMotionDuration.Name);
        SetDynamicResource(ActiveScaleProperty, AntDesignComponentTokens.SliderActiveScale.Name);
        SetDynamicResource(HandleBorderProperty, AntDesignComponentTokens.SliderHandleBorder.Name);
        SetDynamicResource(ActiveBorderProperty, AntDesignComponentTokens.SliderActiveBorder.Name);
        Unloaded += (_, _) => Stop();
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty p, object? old, object? value)
    {
        base.OnBindablePropertyValueChanged(p, old, value);
        if (p == IsActiveProperty || p == ActiveScaleProperty && IsActive)
        {
            var from = HandleScale; Stop();
            SetValueFromProvider(HandleScaleProperty, IsActive ? ActiveScale : 1d, BindableValuePriority.ThemeTrigger, _appearance);
            if (IsMotionEnabled && MotionDuration > TimeSpan.Zero && GetValueSource(HandleScaleProperty) is not (ValueSource.Local or ValueSource.Binding) && VisualRoot is DrawingScene scene)
                _motion = scene.Animations.StartKeyframes(this, HandleScaleProperty, new DrawingKeyframeTimeline<double>(new[] { new DrawingKeyframe<double>(0, from), new DrawingKeyframe<double>(1, IsActive ? ActiveScale : 1) }, MotionDuration, DrawingInterpolators.Double, easing: DrawingEasing.EaseOut));
            if (_motion is not null) _motion.Completed += Completed;
        }
        if ((p == AreAnimationsEnabledProperty || p == IsReducedMotionPreferredProperty) && !IsMotionEnabled) Stop();
    }
    protected override void ArrangeOverride(Size size) { base.ArrangeOverride(size); LocalInkBounds = new Rect(-2, -2, size.Width + 4, size.Height + 4); }
    protected override void OnDraw(IDrawingContext context)
    {
        if (DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) is not DrawingSlider owner) return;
        var vertical = owner.Orientation == Orientation.Vertical;
        var length = vertical ? LayoutRect.Height : LayoutRect.Width; var cross = vertical ? LayoutRect.Width : LayoutRect.Height;
        var inset = Math.Min(ThumbDiameter / 2, length / 2); var extent = Math.Max(0, length - inset * 2);
        var reverse = owner.IsDirectionReversed ^ vertical ^ (!vertical && DrawingFlowLayout.IsRightToLeft(owner));
        var f = Math.Max(0, Math.Min(1, owner.RangeFraction)); var thickness = Math.Min(TrackThickness, cross);
        Rect Segment(double start, double end) => vertical ? new Rect((cross - thickness) / 2, inset + start * extent, thickness, (end - start) * extent) : new Rect(inset + start * extent, (cross - thickness) / 2, (end - start) * extent, thickness);
        void Fill(Rect rect, Brush? brush) { if (brush is not null && rect.Width > 0 && rect.Height > 0) AntDesignBrushPainter.FillRoundedRectangle(context, rect, CornerRadius, brush); }
        var upper = owner.IsRangeEnabled ? owner.UpperRangeFraction : f;
        var start = owner.IsRangeEnabled ? f : 0;
        // Part elements placed in the presenter slots replace the drawn track segments and thumbs.
        if (!HasIncreasePart) Fill(Segment(0, 1), Background);
        if (!HasDecreasePart) Fill(Segment(reverse ? 1 - upper : start, reverse ? 1 - start : upper), Foreground);
        // Tick marks (TickPlacement != None): Ant-style dots on the track; dots inside the selected range use the track color.
        if (owner.TickPlacement != TickPlacement.None && owner.Maximum > owner.Minimum)
        {
            var dot = Math.Max(2, Math.Min(thickness + 4, ThumbDiameter * 0.6));
            foreach (var tick in owner.TickValues())
            {
                var fraction = (tick - owner.Minimum) / (owner.Maximum - owner.Minimum);
                var center = inset + (reverse ? 1 - fraction : fraction) * extent;
                var rect = vertical ? new Rect((cross - dot) / 2, center - dot / 2, dot, dot) : new Rect(center - dot / 2, (cross - dot) / 2, dot, dot);
                var inRange = fraction >= start - 1e-9 && fraction <= upper + 1e-9;
                if ((inRange ? Foreground : Background) is { } ring) AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(rect).Build(), rect, ring);
                var inner = new Rect(rect.X + 1.5, rect.Y + 1.5, Math.Max(0, dot - 3), Math.Max(0, dot - 3));
                if (HandleFill is { } fill && inner.Width > 0) AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(inner).Build(), inner, fill);
            }
        }
        void Thumb(double fraction, bool active)
        {
            var center = inset + (reverse ? 1 - fraction : fraction) * extent;
            var d = Math.Min(Math.Min(length, cross), ThumbDiameter * (active ? HandleScale : 1));
            var rect = vertical ? new Rect((cross - d) / 2, center - d / 2, d, d) : new Rect(center - d / 2, (cross - d) / 2, d, d);
            if (ThumbBrush is { } outline) AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(rect).Build(), rect, outline);
            var border = IsActive && active ? ActiveBorder : HandleBorder;
            var inside = new Rect(rect.X + border, rect.Y + border, Math.Max(0, d - border * 2), Math.Max(0, d - border * 2));
            if (HandleFill is { } fill && inside.Width > 0) AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(inside).Build(), inside, fill);
        }
        if (owner.IsRangeEnabled && owner.ActiveThumb == DrawingSliderThumb.Lower) { if (!HasUpperThumbPart) Thumb(upper, false); if (!HasThumbPart) Thumb(f, true); }
        else { if (!HasThumbPart) Thumb(f, !owner.IsRangeEnabled); if (owner.IsRangeEnabled && !HasUpperThumbPart) Thumb(upper, true); }
    }
    private void Completed(object? sender, EventArgs e) => Stop();
    private void Stop() { var motion = _motion; _motion = null; if (motion is not null) { motion.Completed -= Completed; motion.Dispose(); } }
    protected override void OnReleaseDrawingResources() { Stop(); base.OnReleaseDrawingResources(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { Stop(); base.OnVisualRootChanged(e); }
    protected override void OnDispose() { Stop(); base.OnDispose(); }
}
