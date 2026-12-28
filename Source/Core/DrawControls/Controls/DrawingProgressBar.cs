using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless progress display. Indeterminate frames use an optional host clock, not a timer.</summary>
[DrawingPseudoClasses("horizontal", "indeterminate", "vertical")]
public partial class DrawingProgressBar : DrawingRangeBase, IDrawingProgressBar, ICompositionContentRequirementsProvider
{
    protected override bool DrawOwnBackground => false;
    public CompositionContentRequirements CompositionRequirements => IsIndeterminate && IsMotionEnabled
        ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;
    public static readonly BindableProperty<DrawingProgressBar, Orientation> OrientationProperty =
        BindableProperty<DrawingProgressBar, Orientation>.Create(nameof(Orientation), Orientation.Horizontal,
            validateValue: static (_, value) => value is Orientation.Horizontal or Orientation.Vertical, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingProgressBar, bool> IsIndeterminateProperty =
        BindableProperty<DrawingProgressBar, bool>.Create(nameof(IsIndeterminate), false,
            propertyChanged: static (p, _, _) => { p.SynchronizeClock(); p.UpdateIndicator(); });
    public static readonly BindableProperty<DrawingProgressBar, bool> ShowProgressTextProperty =
        BindableProperty<DrawingProgressBar, bool>.Create(nameof(ShowProgressText), false, propertyChanged: static (p, _, _) => p.RefreshText());
    public static readonly BindableProperty<DrawingProgressBar, string> ProgressTextFormatProperty =
        BindableProperty<DrawingProgressBar, string>.Create(nameof(ProgressTextFormat), "{0:0}%",
            validateValue: static (_, value) => ValidFormat(value), propertyChanged: static (p, _, _) => p.RefreshText());
    private static readonly BindablePropertyKey<DrawingProgressBar, string> ProgressTextKey =
        BindableProperty<DrawingProgressBar, string>.CreateReadOnly(nameof(ProgressText), "", options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingProgressBar, string> ProgressTextProperty = ProgressTextKey.BindableProperty;
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public bool IsIndeterminate { get => GetValue(IsIndeterminateProperty); set => SetValue(IsIndeterminateProperty, value); }
    public bool ShowProgressText { get => GetValue(ShowProgressTextProperty); set => SetValue(ShowProgressTextProperty, value); }
    public string ProgressTextFormat { get => GetValue(ProgressTextFormatProperty); set => SetValue(ProgressTextFormatProperty, value); }
    public string ProgressText => GetValue(ProgressTextProperty);
    /// <summary>Optional completed-success portion in the same units as Value, clipped to the total progress.</summary>
    public static readonly BindableProperty<DrawingProgressBar, double?> SuccessValueProperty = BindableProperty<DrawingProgressBar, double?>.Create(nameof(SuccessValue), null, validateValue: static (_, v) => v is null || !double.IsNaN(v.Value) && !double.IsInfinity(v.Value), options: BindablePropertyOptions.AffectsRender);
    public double? SuccessValue { get => GetValue(SuccessValueProperty); set => SetValue(SuccessValueProperty, value); }
    private static readonly BindablePropertyKey<DrawingProgressBar, double> SuccessFractionKey = BindableProperty<DrawingProgressBar, double>.CreateReadOnly(nameof(SuccessFraction), 0d, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingProgressBar, double> SuccessFractionProperty = SuccessFractionKey.BindableProperty;
    public double SuccessFraction => GetValue(SuccessFractionProperty);
    private void RefreshSuccessFraction()
    {
        var fraction = 0d;
        if (SuccessValue is double value && Maximum > Minimum)
        {
            var scale = Math.Max(Math.Abs(Minimum), Math.Abs(Maximum));
            fraction = Math.Max(0, Math.Min(RangeFraction, (value / scale - Minimum / scale) / (Maximum / scale - Minimum / scale)));
        }
        SetValue(SuccessFractionKey, fraction);
    }
    internal double IndeterminatePhase { get; private set; }
    private IDrawingFrameClock? _clock;
    private IDisposable? _progressFrames;
    private static bool ValidFormat(string value)
    { if (value is null) return false; try { _ = string.Format(CultureInfo.CurrentCulture, value, 0d, 0d, 100d, 0d); return true; } catch (FormatException) { return false; } }
    private void RefreshText() => SetValue(ProgressTextKey, ShowProgressText && !IsIndeterminate ?
        string.Format(CultureInfo.CurrentCulture, ProgressTextFormat, RangeFraction * 100, Value, Maximum, Minimum) : "");
    protected override void OnValueChanged() { RefreshText(); base.OnValueChanged(); UpdateIndicator(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == RangeFractionProperty) SetValue(PercentageKey, RangeFraction * 100); if (property == SuccessValueProperty || property == RangeFractionProperty || property == MinimumProperty || property == MaximumProperty) RefreshSuccessFraction(); if (property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty) SynchronizeClock(); if (property == RangeFractionProperty || property == MinimumProperty || property == MaximumProperty || property == IsIndeterminateProperty) RefreshText(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); SynchronizeClock(); }
    private void SynchronizeClock()
    {
        var clock = !IsDisposed && IsIndeterminate && IsMotionEnabled ? VisualRoot as IDrawingFrameClock : null;
        if (ReferenceEquals(clock, _clock) && (clock is null || _progressFrames is not null)) return;
        StopClock(); _clock = clock;
        IDisposable? frames;
        try { frames = clock?.SubscribeFrames(this, Advance, StopClock); }
        catch { StopClock(); throw; }
        if (!ReferenceEquals(_clock, clock)) { frames?.Dispose(); return; }
        _progressFrames = frames;
    }
    private void StopClock()
    {
        var frames = _progressFrames; _progressFrames = null; _clock = null;
        frames?.Dispose();
    }
    internal bool Advance(TimeSpan delta)
    {
        if (!IsIndeterminate || IsDisposed || !IsMotionEnabled) { StopClock(); return false; }
        for (IDrawingElement? element = this; element is not null; element = element.VisualParent)
            if (!element.IsVisible || element.IsDisposed) return false;
        IndeterminatePhase = (IndeterminatePhase + Math.Max(0, delta.TotalSeconds) / 1.5) % 1;
        UpdateIndicator(); InvalidateVisual(); return true;
    }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; yield return Orientation == Orientation.Horizontal ? "horizontal" : "vertical"; if (IsIndeterminate) yield return "indeterminate"; }
    protected override void OnDraw(IDrawingContext context)
    { SynchronizeClock(); base.OnDraw(context); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { StopClock(); AttachIndicator(null); base.OnTemplateRemoving(e); }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    { base.OnApplyTemplate(e); SynchronizeClock(); AttachIndicator(e.NameScope.Find<DrawingElement>("PART_Indicator")); }
    protected override void OnReleaseDrawingResources() { StopClock(); base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { StopClock(); base.OnDispose(); }
}
