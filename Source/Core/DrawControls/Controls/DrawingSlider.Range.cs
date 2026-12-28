using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingSlider : IDrawingSequentialFocusNavigation
{
    static DrawingSlider()
    {
        RegisterSliderInputs();
        ValueProperty.OverrideMetadata<DrawingSlider, double>(0d, coerceValue: static (c, value) => Finite(value) ? Math.Max(c.Minimum, Math.Min(c.IsRangeEnabled ? Math.Min(c.Maximum, c.UpperValue) : c.Maximum, value)) : value);
    }
    public static readonly BindableProperty<DrawingSlider, bool> IsRangeEnabledProperty = BindableProperty<DrawingSlider, bool>.Create(nameof(IsRangeEnabled), false, propertyChanged: static (c, _, _) => c.NormalizeEndpoints(), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSlider, double> UpperValueProperty = BindableProperty<DrawingSlider, double>.Create(nameof(UpperValue), 100d,
        validateValue: static (_, v) => Finite(v), coerceValue: static (c, v) => Finite(v) ? Math.Max(c.IsRangeEnabled ? c.Value : c.Minimum, Math.Max(c.Minimum, Math.Min(c.Maximum, v))) : v,
        propertyChanged: static (c, _, _) => c.UpdateUpperFraction(), defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingSlider, DrawingSliderThumb> ActiveThumbProperty = BindableProperty<DrawingSlider, DrawingSliderThumb>.Create(nameof(ActiveThumb), DrawingSliderThumb.Lower,
        validateValue: static (_, v) => v is DrawingSliderThumb.Lower or DrawingSliderThumb.Upper, defaultBindingMode: BindingMode.TwoWay, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSlider, bool> IsRangeDragEnabledProperty = BindableProperty<DrawingSlider, bool>.Create(nameof(IsRangeDragEnabled), false);
    private static readonly BindablePropertyKey<DrawingSlider, double> UpperRangeFractionKey = BindableProperty<DrawingSlider, double>.CreateReadOnly(nameof(UpperRangeFraction), 1d, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSlider, double> UpperRangeFractionProperty = UpperRangeFractionKey.BindableProperty;
    public bool IsRangeEnabled { get => GetValue(IsRangeEnabledProperty); set => SetValue(IsRangeEnabledProperty, value); }
    public double UpperValue { get => GetValue(UpperValueProperty); set => SetValue(UpperValueProperty, value); }
    public double UpperRangeFraction => GetValue(UpperRangeFractionProperty);
    public DrawingSliderThumb ActiveThumb { get => GetValue(ActiveThumbProperty); set => SetValue(ActiveThumbProperty, value); }
    public bool IsRangeDragEnabled { get => GetValue(IsRangeDragEnabledProperty); set => SetValue(IsRangeDragEnabledProperty, value); }
    private bool _normalizingEndpoints, _dragWholeRange;
    private double _rangeStart, _lowerStart, _upperStart;
    private void NormalizeEndpoints()
    {
        if (_normalizingEndpoints) return; _normalizingEndpoints = true;
        try { ReCoerceValue(UpperValueProperty); ReCoerceValue(ValueProperty); UpdateUpperFraction(); if (!IsRangeEnabled) ActiveThumb = DrawingSliderThumb.Lower; }
        finally { _normalizingEndpoints = false; }
    }
    private void UpdateUpperFraction()
    {
        var scale = Math.Max(Math.Abs(Minimum), Math.Abs(Maximum));
        SetValue(UpperRangeFractionKey, Maximum <= Minimum ? 0 : Math.Max(0, Math.Min(1, (UpperValue / scale - Minimum / scale) / (Maximum / scale - Minimum / scale))));
        InvalidateVisual();
    }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        if (!IsDisposed && (property == MinimumProperty || property == MaximumProperty || property == ValueProperty || property == UpperValueProperty)) NormalizeEndpoints();
    }
    private double Snap(double value)
    {
        value = Math.Max(Minimum, Math.Min(Maximum, value));
        if (!IsSnapToTickEnabled) return value;
        if (HasExplicitTicks) return SnapToExplicitTick(value);
        var ticks = (value - Minimum) / TickFrequency; if (!Finite(ticks)) return value;
        var snapped = Minimum + Math.Round(ticks, MidpointRounding.AwayFromZero) * TickFrequency;
        return Math.Abs(Maximum - value) < Math.Abs(snapped - value) ? Maximum : snapped;
    }
    public void SetInteractiveUpperValue(double value)
    { if (IsRangeEnabled && IsInputEnabled && Finite(value)) UpperValue = Math.Max(Value, Snap(value)); }
    private void BeginRangeDrag(InteractionPointerInput e, double desired)
    {
        var lowerDistance = Math.Abs(desired - RangeFraction) * TrackLength;
        var upperDistance = Math.Abs(desired - UpperRangeFraction) * TrackLength;
        var radius = (_track?.ThumbDiameter ?? 14) / 2 + 2;
        _dragWholeRange = IsRangeDragEnabled && desired > RangeFraction && desired < UpperRangeFraction && Math.Min(lowerDistance, upperDistance) > radius;
        if (!_dragWholeRange) ActiveThumb = lowerDistance < upperDistance ? DrawingSliderThumb.Lower : upperDistance < lowerDistance ? DrawingSliderThumb.Upper : ActiveThumb;
        var fraction = ActiveThumb == DrawingSliderThumb.Lower ? RangeFraction : UpperRangeFraction;
        if (!_dragWholeRange && !IsMoveToPointEnabled && Math.Min(lowerDistance, upperDistance) > radius)
        { SetInteractiveValue((ActiveThumb == DrawingSliderThumb.Lower ? Value : UpperValue) + (desired > fraction ? LargeChange : -LargeChange)); return; }
        _pointer = e.PointerId; _rangeStart = desired; _lowerStart = Value; _upperStart = UpperValue;
        _dragOffset = IsMoveToPointEnabled ? 0 : (desired - fraction) * TrackLength;
        if (!_dragWholeRange && IsMoveToPointEnabled) SetInteractiveValue(ValueAt(Math.Max(0, Math.Min(1, desired))));
        InvalidateVisual();
    }
    private void MoveRangeDrag(InteractionPointerInput e)
    {
        if (FractionAt(e) is not double physical || TrackLength <= 0) return;
        var desired = Reversed ? 1 - physical : physical;
        if (!_dragWholeRange) { SetInteractiveValue(ValueAt(Math.Max(0, Math.Min(1, desired - _dragOffset / TrackLength)))); return; }
        var span = Maximum - Minimum; if (!Finite(span)) return;
        var delta = (desired - _rangeStart) * span;
        if (IsSnapToTickEnabled) delta = Math.Round(delta / TickFrequency, MidpointRounding.AwayFromZero) * TickFrequency;
        delta = Math.Max(Minimum - _lowerStart, Math.Min(Maximum - _upperStart, delta));
        using var update = DrawingUpdates.Begin(this);
        if (delta >= 0) { UpperValue = _upperStart + delta; Value = _lowerStart + delta; }
        else { Value = _lowerStart + delta; UpperValue = _upperStart + delta; }
    }
    private bool HandleRangeKey(KeyEventArgs e, Key action, bool previous)
    {
        if (e.Handled || e.IsComposing || !IsFocused || !IsInputEnabled) return false;
        if (action == Key.Tab)
        { e.Handled = MoveFocusWithin(previous); return e.Handled; }
        var amount = IsSnapToTickEnabled ? Math.Max(SmallChange, TickFrequency) : SmallChange;
        var step = IsDirectionReversed ? -amount : amount;
        var current = ActiveThumb == DrawingSliderThumb.Lower ? Value : UpperValue;
        var key = DrawingFlowLayout.LogicalKey(this, action);
        var next = key switch { Key.Home => Minimum, Key.End => Maximum, Key.Left or Key.Down => current - step, Key.Right or Key.Up => current + step, Key.PageDown => current - LargeChange, Key.PageUp => current + LargeChange, _ => double.NaN };
        if (double.IsNaN(next)) return false;
        SetInteractiveValue(Finite(next) ? next : next > 0 ? Maximum : Minimum); e.Handled = true; return true;
    }
    public bool MoveFocusWithin(bool reverse)
    {
        if (!IsRangeEnabled || !IsInputEnabled || !IsFocused) return false;
        if (!reverse && ActiveThumb == DrawingSliderThumb.Lower || reverse && ActiveThumb == DrawingSliderThumb.Upper)
        { ActiveThumb = reverse ? DrawingSliderThumb.Lower : DrawingSliderThumb.Upper; return true; }
        return false;
    }
    public void EnterSequentialFocus(bool reverse)
    { if (IsRangeEnabled) ActiveThumb = reverse ? DrawingSliderThumb.Upper : DrawingSliderThumb.Lower; }
    public override DrawingSemanticRangeState SemanticRangeState => !IsRangeEnabled ? base.SemanticRangeState : new(
        ActiveThumb == DrawingSliderThumb.Lower ? Minimum : Value, ActiveThumb == DrawingSliderThumb.Lower ? UpperValue : Maximum,
        ActiveThumb == DrawingSliderThumb.Lower ? Value : UpperValue, SmallChange, LargeChange, false);
    public override bool SetSemanticRangeValue(double value)
    {
        if (!IsRangeEnabled) return base.SetSemanticRangeValue(value);
        var state = SemanticRangeState; if (!IsVisible || !IsInputEnabled || !Finite(value) || value < state.Minimum || value > state.Maximum) return false;
        if (ActiveThumb == DrawingSliderThumb.Lower) Value = value; else UpperValue = value;
        return (ActiveThumb == DrawingSliderThumb.Lower ? Value : UpperValue) == value;
    }
}
