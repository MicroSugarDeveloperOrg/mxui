using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless finite range. Limits are normalized before publishing the effective value.</summary>
public abstract partial class DrawingRangeBase : DrawingTemplatedControl, IDrawingRange
{
    public static readonly BindableProperty<DrawingRangeBase, double> MinimumProperty =
        BindableProperty<DrawingRangeBase, double>.Create(nameof(Minimum), 0d,
            validateValue: static (_, value) => Finite(value), propertyChanged: static (c, _, _) => c.NormalizeRange());
    public static readonly BindableProperty<DrawingRangeBase, double> MaximumProperty =
        BindableProperty<DrawingRangeBase, double>.Create(nameof(Maximum), 100d,
            coerceValue: static (c, value) => Finite(value) ? Math.Max(c.Minimum, value) : value,
            validateValue: static (_, value) => Finite(value), propertyChanged: static (c, _, _) => c.NormalizeRange());
    public static readonly BindableProperty<DrawingRangeBase, double> ValueProperty =
        BindableProperty<DrawingRangeBase, double>.Create(nameof(Value), 0d,
            validateValue: static (_, value) => Finite(value),
            coerceValue: static (c, value) => Finite(value) ? Math.Max(c.Minimum, Math.Min(Math.Max(c.Minimum, c.Maximum), value)) : value,
            propertyChanged: static (c, _, _) => c.OnValueChanged(), defaultBindingMode: BindingMode.TwoWay);
    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public event EventHandler? ValueChanged;
    private static readonly BindablePropertyKey<DrawingRangeBase, double> RangeFractionKey =
        BindableProperty<DrawingRangeBase, double>.CreateReadOnly(nameof(RangeFraction), 0d, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingRangeBase, double> RangeFractionProperty = RangeFractionKey.BindableProperty;
    public double RangeFraction => GetValue(RangeFractionProperty);
    private double CalculateFraction()
    {
        if (Maximum <= Minimum) return 0;
        // Scaling first also handles ranges whose subtraction would overflow.
        var scale = Math.Max(Math.Abs(Minimum), Math.Abs(Maximum));
        return Math.Max(0, Math.Min(1, (Value / scale - Minimum / scale) / (Maximum / scale - Minimum / scale)));
    }
    internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    internal static bool Positive(double value) => Finite(value) && value > 0;
    private bool _normalizing;
    private void NormalizeRange()
    {
        if (_normalizing) return;
        _normalizing = true;
        try
        {
            if (Maximum < Minimum) ReCoerceValue(MaximumProperty);
            var value = Value;
            if (value < Minimum || value > Maximum) ReCoerceValue(ValueProperty);
        }
        finally { _normalizing = false; }
        SetValue(RangeFractionKey, CalculateFraction());
        InvalidateVisual();
    }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        // A limit written from inside a limit callback may be guarded until this point.
        if (!IsDisposed && (property == MinimumProperty || property == MaximumProperty || property == ValueProperty)) NormalizeRange();
    }
    protected virtual void OnValueChanged() { SetValue(RangeFractionKey, CalculateFraction()); InvalidateVisual(); ValueChanged?.Invoke(this, EventArgs.Empty); }
    internal double ValueAt(double fraction) => (1 - fraction) * Minimum + fraction * Maximum;
}
