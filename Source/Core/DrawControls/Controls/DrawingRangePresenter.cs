using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional vector track part. All appearance is supplied by template brush/dimension properties.</summary>
[DrawingPseudoClasses("horizontal", "vertical")]
public partial class DrawingRangePresenter : DrawingControl
{
    public static readonly BindableProperty<DrawingRangePresenter, Brush?> ForegroundProperty =
        BindableProperty<DrawingRangePresenter, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingRangePresenter, Brush?> ThumbBrushProperty =
        BindableProperty<DrawingRangePresenter, Brush?>.Create(nameof(ThumbBrush), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingRangePresenter, double> ThumbDiameterProperty =
        BindableProperty<DrawingRangePresenter, double>.Create(nameof(ThumbDiameter), 14d, validateValue: static (_, value) => DrawingRangeBase.Positive(value), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingRangePresenter, double> TrackThicknessProperty =
        BindableProperty<DrawingRangePresenter, double>.Create(nameof(TrackThickness), 4d, validateValue: static (_, value) => DrawingRangeBase.Positive(value), options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Scrollbar thumb cross-axis size. Zero uses the full cross-axis size; animation never changes layout or thumb travel.</summary>
    public static readonly BindableProperty<DrawingRangePresenter, double> ThumbThicknessProperty =
        BindableProperty<DrawingRangePresenter, double>.Create(nameof(ThumbThickness), 0d,
            validateValue: static (_, value) => DrawingRangeBase.Finite(value) && value >= 0, options: BindablePropertyOptions.AffectsRender);
    public double ThumbThickness { get => GetValue(ThumbThicknessProperty); set => SetValue(ThumbThicknessProperty, value); }
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public Brush? ThumbBrush { get => GetValue(ThumbBrushProperty); set => SetValue(ThumbBrushProperty, value); }
    public double ThumbDiameter { get => GetValue(ThumbDiameterProperty); set => SetValue(ThumbDiameterProperty, value); }
    public double TrackThickness { get => GetValue(TrackThicknessProperty); set => SetValue(TrackThicknessProperty, value); }
    public DrawingRangePresenter() => IsHitTestVisible = false;
    protected override bool DrawOwnBackground => false;
    /// <summary>Standard Track :horizontal / :vertical, from the owning range control's orientation.</summary>
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        var vertical = ((Owner as DrawingSlider)?.Orientation ?? (Owner as DrawingProgressBar)?.Orientation) == Orientation.Vertical;
        yield return vertical ? "vertical" : "horizontal";
    }
    private DrawingRangeBase? Owner => DrawingTree.GetTemplateOwner(this) as DrawingRangeBase;
    protected override void OnDraw(IDrawingContext context)
    {
        if (Owner is not { } owner) return;
        var slider = owner as DrawingSlider; var progress = owner as DrawingProgressBar;
        var vertical = (slider?.Orientation ?? progress?.Orientation) == Orientation.Vertical;
        var reversed = slider is not null ? slider.VisualReversed : vertical || DrawingFlowLayout.IsRightToLeft(owner);
        var length = vertical ? LayoutRect.Height : LayoutRect.Width; var cross = vertical ? LayoutRect.Width : LayoutRect.Height;
        var inset = slider is null ? 0 : Math.Min(ThumbDiameter / 2, length / 2);
        var extent = Math.Max(0, length - inset * 2); var thickness = Math.Min(TrackThickness, cross);
        Rect Segment(double start, double end) => vertical ? new Rect((cross - thickness) / 2, inset + start * extent, thickness, (end - start) * extent) :
            new Rect(inset + start * extent, (cross - thickness) / 2, (end - start) * extent, thickness);
        void Fill(Rect rect, Brush? brush)
        { if (brush is not null && rect.Width > 0 && rect.Height > 0) DrawingBrushPainter.FillRoundedRectangle(context, rect, CornerRadius, brush); }
        // Slider tracks connect thumb centers. A scrollbar track covers the entire
        // viewport edge; only the thumb's travel is inset by half its length.
        // A part element placed in a slot (DrawingRangePresenter.Parts) replaces the corresponding drawn part.
        if (HasIncreasePart) { }
        else if (slider is DrawingScrollBar)
            Fill(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), Background);
        else Fill(Segment(0, 1), Background);
        var fraction = Math.Max(0, Math.Min(1, owner.RangeFraction));
        if (HasDecreasePart) { }
        else if (progress is { IsIndeterminate: true })
        {
            var start = progress.IndeterminatePhase * 1.3 - .3;
            Fill(Segment(Math.Max(0, start), Math.Min(1, start + .3)), Foreground);
        }
        else if (slider is { IsRangeEnabled: true }) Fill(Segment(reversed ? 1 - slider.UpperRangeFraction : fraction, reversed ? 1 - fraction : slider.UpperRangeFraction), Foreground);
        else Fill(Segment(reversed ? 1 - fraction : 0, reversed ? 1 : fraction), Foreground);
        if (slider is null || ThumbBrush is null || HasThumbPart && (slider is DrawingScrollBar || !slider.IsRangeEnabled || HasUpperThumbPart)) return;
        var center = inset + (reversed ? 1 - fraction : fraction) * extent;
        if (slider is DrawingScrollBar)
        {
            var thumbCross = ThumbThickness > 0 ? Math.Min(cross, ThumbThickness) : cross;
            var bar = vertical ? new Rect((cross - thumbCross) / 2, center - ThumbDiameter / 2, thumbCross, Math.Min(length, ThumbDiameter)) :
                new Rect(center - ThumbDiameter / 2, (cross - thumbCross) / 2, Math.Min(length, ThumbDiameter), thumbCross);
            Fill(bar, ThumbBrush); return;
        }
        var diameter = Math.Min(ThumbDiameter, Math.Min(length, cross));
        var thumb = vertical ? new Rect((cross - diameter) / 2, center - diameter / 2, diameter, diameter) :
            new Rect(center - diameter / 2, (cross - diameter) / 2, diameter, diameter);
        if (!HasThumbPart) DrawingBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(thumb).Build(), thumb, ThumbBrush);
        if (slider.IsRangeEnabled && !HasUpperThumbPart)
        {
            var upper = inset + (reversed ? 1 - slider.UpperRangeFraction : slider.UpperRangeFraction) * extent;
            var second = vertical ? new Rect((cross - diameter) / 2, upper - diameter / 2, diameter, diameter) : new Rect(upper - diameter / 2, (cross - diameter) / 2, diameter, diameter);
            DrawingBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(second).Build(), second, ThumbBrush);
        }
    }
}
