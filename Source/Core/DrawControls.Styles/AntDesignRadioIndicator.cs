using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Filled checked ring and shrinking inner dot; independent of radio group behavior.</summary>
public sealed class AntDesignRadioIndicator : DrawingCheckIndicator
{
    protected override Rect? DefaultLocalInkBounds
    {
        get
        {
            var d = Math.Min(LayoutRect.Width, LayoutRect.Height);
            var borderWidth = BorderThickness.Max;
            if (double.IsNaN(DotScale) || double.IsInfinity(DotScale) || double.IsNaN(borderWidth) || double.IsInfinity(borderWidth)) return null;
            // This painter overrides the base indicator. Declare its own ink, including
            // third-party oversized dots/strokes, without clipping the user's template.
            var extra = Math.Max(0, Math.Max(d * (DotScale * .5 - 1) / 2, (borderWidth - d) / 2 + .01));
            return new Rect(-extra, -extra, LayoutRect.Width + 2 * extra, LayoutRect.Height + 2 * extra);
        }
    }
    public static readonly BindableProperty<AntDesignRadioIndicator, double> DotScaleProperty = BindableProperty<AntDesignRadioIndicator, double>.Create(nameof(DotScale), 1d, options: BindablePropertyOptions.AffectsRender);
    public double DotScale { get => GetValue(DotScaleProperty); set => SetValue(DotScaleProperty, value); }
    private DrawingValueAnimationHandle? _motion;
    protected override bool DrawOwnBackground => false;
    public AntDesignRadioIndicator() { Unloaded += (_, _) => Stop(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty p, object? old, object? value)
    {
        base.OnBindablePropertyValueChanged(p, old, value);
        if (p == IsCheckedProperty)
        {
            Stop();
            if (IsChecked == true && IsMotionEnabled && GetValueSource(DotScaleProperty) is not (ValueSource.Local or ValueSource.Binding) && VisualRoot is DrawingScene scene)
                _motion = scene.Animations.StartKeyframes(this, DotScaleProperty, new DrawingKeyframeTimeline<double>(new[] { new DrawingKeyframe<double>(0, 0), new DrawingKeyframe<double>(1, 1) }, TimeSpan.FromMilliseconds(200), DrawingInterpolators.Double, easing: DrawingEasing.EaseOut));
            if (_motion is not null) _motion.Completed += Completed;
        }
        if ((p == AreAnimationsEnabledProperty || p == IsReducedMotionPreferredProperty) && !IsMotionEnabled) Stop();
    }
    protected override void OnDraw(IDrawingContext context)
    {
        var d = Math.Min(LayoutRect.Width, LayoutRect.Height); if (d <= 0) return;
        var rect = new Rect((LayoutRect.Width - d) / 2, (LayoutRect.Height - d) / 2, d, d);
        var outline = new DrawingPathBuilder().AddEllipse(rect).Build();
        var fill = IsChecked == true ? BorderBrush : Background;
        if (fill is { } brush) AntDesignBrushPainter.FillPath(context, outline, rect, brush);
        if (BorderBrush is SolidColorBrush border)
        {
            var borderWidth = BorderThickness.Max;
            var inset = Math.Min(d / 2, borderWidth / 2);
            context.StrokePath(new DrawingPathBuilder().AddEllipse(new Rect(rect.X + inset, rect.Y + inset, Math.Max(.01, d - 2 * inset), Math.Max(.01, d - 2 * inset))).Build(), border.Color, borderWidth);
        }
        if (IsChecked != true || Foreground is not { } dot) return;
        var diameter = d * .5 * DotScale; if (diameter <= 0) return;
        var marker = new Rect(rect.X + (d - diameter) / 2, rect.Y + (d - diameter) / 2, diameter, diameter);
        AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(marker).Build(), marker, dot);
    }
    private void Completed(object? sender, EventArgs e) => Stop();
    private void Stop() { var motion = _motion; _motion = null; if (motion is not null) { motion.Completed -= Completed; motion.Dispose(); } }
    protected override void OnReleaseDrawingResources() { Stop(); base.OnReleaseDrawingResources(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { Stop(); base.OnVisualRootChanged(e); }
    protected override void OnDispose() { Stop(); base.OnDispose(); }
}
