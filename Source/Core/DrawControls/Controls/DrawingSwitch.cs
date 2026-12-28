using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Two-state, lookless switch. Loading reserves input without changing its bound value.</summary>
public partial class DrawingSwitch : DrawingToggleButton, IDrawingSwitch
{
    public static readonly BindableProperty<DrawingSwitch, object?> CheckedContentProperty =
        BindableProperty<DrawingSwitch, object?>.Create(nameof(CheckedContent), null, validateValue: static (c, v) => CanAcceptSlot(c, v, c.CheckedContent), propertyChanged: static (c, old, value) => c.ChangeSlot(old, value), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSwitch, object?> UncheckedContentProperty =
        BindableProperty<DrawingSwitch, object?>.Create(nameof(UncheckedContent), null, validateValue: static (c, v) => CanAcceptSlot(c, v, c.UncheckedContent), propertyChanged: static (c, old, value) => c.ChangeSlot(old, value), options: BindablePropertyOptions.AffectsMeasure);
    public object? CheckedContent { get => GetValue(CheckedContentProperty); set => SetValue(CheckedContentProperty, value); }
    public object? UncheckedContent { get => GetValue(UncheckedContentProperty); set => SetValue(UncheckedContentProperty, value); }
    private void ChangeSlot(object? old, object? value)
    {
        if (old is IDrawingElement before) { before.Disposed -= SlotDisposed; LogicalOnlyChildren.Remove(before); }
        if (value is IDrawingElement after) { LogicalOnlyChildren.Add(after); after.Disposed += SlotDisposed; }
    }
    private void SlotDisposed(object? sender, EventArgs e)
    { if (ReferenceEquals(CheckedContent, sender)) CheckedContent = null; if (ReferenceEquals(UncheckedContent, sender)) UncheckedContent = null; }
    protected override void OnDispose()
    {
        if (CheckedContent is IDrawingElement checkedPart) checkedPart.Disposed -= SlotDisposed;
        if (UncheckedContent is IDrawingElement uncheckedPart) uncheckedPart.Disposed -= SlotDisposed;
        base.OnDispose();
    }
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingSwitch);
    // Keep the public name while sharing one identity with button bindings and templates.
    public new static readonly BindableProperty<DrawingButton, bool> IsLoadingProperty = DrawingButton.IsLoadingProperty;
    public override bool IsLoading { get => GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }
    public override bool IsEnabledEffective => !IsLoading && base.IsEnabledEffective;
    protected override void Toggle() { if (CommitDrag()) return; IsChecked = IsChecked != true; }
}
