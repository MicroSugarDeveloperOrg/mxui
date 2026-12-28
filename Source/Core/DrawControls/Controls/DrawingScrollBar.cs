using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Viewport-proportional scalar scrollbar; standalone or bound to a drawing scroll offset.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_Track", typeof(DrawingRangePresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_DecreaseButton", typeof(DrawingRepeatButton), DrawingTemplatePartRequirement.Optional, Alias = "PART_LineUpButton")]
[DrawingTemplatePart("PART_IncreaseButton", typeof(DrawingRepeatButton), DrawingTemplatePartRequirement.Optional, Alias = "PART_LineDownButton")]
public partial class DrawingScrollBar : DrawingSlider, IDrawingScrollBar
{
    public static readonly BindableProperty<DrawingScrollBar, bool> AutoHideProperty =
        BindableProperty<DrawingScrollBar, bool>.Create(nameof(AutoHide), false);
    /// <summary>Presentation policy available to templates; the control does not enforce opacity or reveal behavior.</summary>
    public bool AutoHide { get => GetValue(AutoHideProperty); set => SetValue(AutoHideProperty, value); }
    private DrawingRepeatButton? _decrease, _increase;
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.Unset)]
    public static readonly BindableProperty<DrawingScrollBar, double> ViewportSizeProperty =
        BindableProperty<DrawingScrollBar, double>.Create(nameof(ViewportSize), 10d,
            validateValue: static (_, v) => Finite(v) && v >= 0, propertyChanged: static (s, _, _) => s.UpdateThumb());
    public double ViewportSize { get => GetValue(ViewportSizeProperty); set => SetValue(ViewportSizeProperty, value); }
    private DrawingRangePresenter? _part;
    // Hosts must synchronize the accepted offset after the Value setter's reentrancy
    // guard is released; ValueChanged still runs inside that guard.
    internal event EventHandler? ValueSetCompleted;
    public DrawingScrollBar() => LargeChange = 10;
    internal override bool TryStartDrag(InteractionPointerInput input)
    {
        // Disabled/hidden end buttons must not turn their gutters into paging targets.
        if (_part is not null && (_decrease is not null || _increase is not null))
        {
            var x = input.Position.X; var y = input.Position.Y;
            for (IDrawingElement? part = _part; part is not null && !ReferenceEquals(part, this); part = part.VisualParent)
            { x -= part.LayoutRect.X; y -= part.LayoutRect.Y; }
            if (!new Rect(0, 0, _part.LayoutRect.Width, _part.LayoutRect.Height).Contains(x, y)) return false;
        }
        BeginInteraction(ScrollInteraction.Page); try { return base.TryStartDrag(input); } finally { EndInteraction(); }
    }
    protected override bool Reversed => IsDirectionReversed ^ (Orientation == Orientation.Horizontal && DrawingFlowLayout.IsRightToLeft(this));
    protected override double NavigationValue(Key key, double step) => key switch
    { Key.Up => Value - step, Key.Down => Value + step,
        Key.PageUp => Value - (IsDirectionReversed ? -LargeChange : LargeChange),
        Key.PageDown => Value + (IsDirectionReversed ? -LargeChange : LargeChange), _ => base.NavigationValue(key, step) };
    private void UpdateThumb()
    {
        if (_part is not { IsDisposed: false } part) return;
        var length = Orientation == Orientation.Horizontal ? part.LayoutRect.Width : part.LayoutRect.Height;
        var span = Maximum - Minimum;
        var scale = Math.Max(ViewportSize, Math.Max(Math.Abs(Minimum), Math.Abs(Maximum)));
        var scaledSpan = double.IsInfinity(span) ? Maximum / scale - Minimum / scale : scale > 0 ? span / scale : 0;
        var scaledViewport = scale > 0 ? ViewportSize / scale : 0;
        var fraction = span <= 0 ? 1 : scaledViewport / (scaledSpan + scaledViewport);
        part.ThumbDiameter = Math.Max(1, Math.Min(Math.Max(1, length), Math.Max(12, length * fraction)));
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == MinimumProperty || property == MaximumProperty || property == OrientationProperty) UpdateThumb();
        if (property == MinimumProperty || property == MaximumProperty || property == ValueProperty || property == IsDirectionReversedProperty) UpdateArrowAvailability();
        if (property == ValueProperty && oldValue is double from && newValue is double to) RaiseScroll(from, to);
    }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        if (property == ValueProperty && !IsDisposed) ValueSetCompleted?.Invoke(this, EventArgs.Empty);
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e); _part = e.NameScope.Find<DrawingRangePresenter>("PART_Track");
        _decrease = e.NameScope.Find<DrawingRepeatButton>("PART_DecreaseButton"); _increase = e.NameScope.Find<DrawingRepeatButton>("PART_IncreaseButton");
        if (_decrease is not null) { _decrease.Click += Decrease; }
        if (_increase is not null) { _increase.Click += Increase; }
        UpdateThumb(); UpdateArrowAvailability();
    }
    private void Decrease(object? sender, ClickEventArgs e) => StepArrow(IsDirectionReversed ? SmallChange : -SmallChange);
    private void Increase(object? sender, ClickEventArgs e) => StepArrow(IsDirectionReversed ? -SmallChange : SmallChange);
    private void StepArrow(double step)
    {
        var value = Value + step;
        BeginInteraction(ScrollInteraction.Small);
        try { SetInteractiveValue(Finite(value) ? value : step > 0 ? Maximum : Minimum); } finally { EndInteraction(); }
    }
    private void UpdateArrowAvailability()
    {
        if (_decrease is not null) _decrease.IsEnabled = IsDirectionReversed ? Value < Maximum : Value > Minimum;
        if (_increase is not null) _increase.IsEnabled = IsDirectionReversed ? Value > Minimum : Value < Maximum;
    }
    protected override void ArrangeOverride(Size size) { base.ArrangeOverride(size); UpdateThumb(); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        if (_decrease is not null) { _decrease.Click -= Decrease; }
        if (_increase is not null) { _increase.Click -= Increase; }
        _decrease = _increase = null; _part = null; base.OnTemplateRemoving(e);
    }
}
