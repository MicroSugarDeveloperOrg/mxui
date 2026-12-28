using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingRangeBase : IDrawingSemanticRangeElement
{
    public static readonly BindableProperty<DrawingRangeBase, string?> AutomationNameProperty =
        BindableProperty<DrawingRangeBase, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public virtual DrawingSemanticRole SemanticRole => this is IDrawingScrollBar ? DrawingSemanticRole.ScrollBar :
        this is IDrawingSlider ? DrawingSemanticRole.Slider : DrawingSemanticRole.ProgressBar;
    public string? SemanticName => AutomationName;
    public bool IsSemanticEnabled => IsInputEnabled;
    public virtual DrawingSemanticRangeState SemanticRangeState => new(Minimum, Maximum, Value,
        this is IDrawingSlider slider ? slider.SmallChange : 0,
        this is IDrawingSlider range ? range.LargeChange : 0, this is not IDrawingSlider,
        IsIndeterminate: this is IDrawingProgressBar progress && progress.IsIndeterminate);
    public virtual bool SetSemanticRangeValue(double value)
    {
        if (IsDisposed || !IsVisible || !IsInputEnabled || SemanticRangeState.IsReadOnly || !Finite(value) || value < Minimum || value > Maximum) return false;
        Value = value; return !IsDisposed && Value == value;
    }
    public bool InvokeSemantic() => !IsDisposed && IsVisible && IsInputEnabled && Focus();
}

public partial class DrawingNumericUpDown : IDrawingSemanticRangeElement
{
    public static readonly BindableProperty<DrawingNumericUpDown, string?> AutomationNameProperty =
        BindableProperty<DrawingNumericUpDown, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.SpinButton;
    public string? SemanticName => AutomationName;
    public bool IsSemanticEnabled => IsInputEnabled;
    public DrawingSemanticRangeState SemanticRangeState => new((double)Minimum, (double)Maximum, (double)(Value ?? 0),
        (double)Increment, (double)Increment, IsReadOnly, HasValue: Value.HasValue);
    public bool SetSemanticRangeValue(double value)
    {
        if (IsDisposed || !IsVisible || !IsInputEnabled || IsReadOnly || !DrawingRangeBase.Finite(value)) return false;
        decimal converted;
        try { converted = (decimal)value; } catch (OverflowException) { return false; }
        if (converted < Minimum || converted > Maximum) return false;
        Value = converted; return !IsDisposed && Value == converted;
    }
    public bool InvokeSemantic() => !IsDisposed && IsVisible && IsInputEnabled && Focus();
}
