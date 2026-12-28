using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Template-configurable knob (standard ToggleSwitch PART_SwitchKnob / PART_MovingKnobs): an element in the Knob slot
// replaces the drawn knob and is arranged at the knob position (left when off, right when on). Visual only; the
// switch keeps the input. Without a knob element the presenter draws as before.
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Knob))]
public partial class DrawingSwitchPresenter : IDrawingContainer
{
    public static readonly BindableProperty<DrawingSwitchPresenter, IDrawingElement?> KnobProperty =
        BindableProperty<DrawingSwitchPresenter, IDrawingElement?>.Create(nameof(Knob), null,
            propertyChanged: static (presenter, oldValue, newValue) => presenter.ChangeKnob(oldValue, newValue), options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Element drawn as the knob; null draws the default knob with ThumbBrush.</summary>
    public IDrawingElement? Knob { get => GetValue(KnobProperty); set => SetValue(KnobProperty, value); }

    private DrawingElementCollection? _knobHost;
    IDrawingElementCollection IDrawingContainer.Children => _knobHost ??= new DrawingElementCollection(this, DrawingChildRelationship.VisualAndLogical);

    private void ChangeKnob(IDrawingElement? oldValue, IDrawingElement? newValue)
    {
        if (IsDisposed) return;
        var host = (DrawingElementCollection)((IDrawingContainer)this).Children;
        if (oldValue is not null) host.Remove(oldValue);
        if (newValue is not null) host.Add(newValue);
        InvalidateVisual();
    }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if ((property == IsCheckedProperty || property == DragPositionProperty) && Knob is not null) InvalidateArrange();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var size = base.MeasureOverride(constraint);
        if (Knob is { IsDisposed: false } knob) knob.Measure(constraint.Width, constraint.Height);
        return size;
    }

    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size);
        if (Knob is not { IsDisposed: false } knob) return;
        // Same geometry as the drawn knob: an inset, the full height, a desired size when the element has one.
        var inset = Math.Max(0, Math.Min(KnobInset, Math.Min(size.Width, size.Height) / 2));
        var diameter = Math.Max(0, Math.Min(size.Width, size.Height) - inset * 2);
        var width = knob.DesiredSize.Width > 0 ? Math.Min(knob.DesiredSize.Width, Math.Max(0, size.Width - inset * 2)) : diameter;
        var height = knob.DesiredSize.Height > 0 ? Math.Min(knob.DesiredSize.Height, Math.Max(0, size.Height - inset * 2)) : diameter;
        var x = inset + Math.Max(0, Math.Min(1, KnobPosition)) * Math.Max(0, size.Width - width - inset * 2);
        knob.Arrange(new Rect(x, (size.Height - height) / 2, width, height));
    }

    /// <summary>Knob position from 0 (off side) to 1 (on side); a presenter with motion reports its animated position.</summary>
    protected virtual double KnobPosition => double.IsNaN(DragPosition) ? IsChecked == true ? 1 : 0 : Math.Max(0, Math.Min(1, DragPosition));
    /// <summary>Gap between the knob and the rail edge.</summary>
    protected virtual double KnobInset => 2;
}
