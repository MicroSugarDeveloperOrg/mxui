using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Option text appearance follows its row; custom text Local values retain precedence.</summary>
public sealed class AntDesignSelectOptionPresenter : DrawingContentPresenter
{
    private readonly object _appearance = new();
    private DrawingTextBlock? _label;
    private void RefreshLabel()
    {
        var next = PresentedContent as DrawingTextBlock;
        if (!ReferenceEquals(next, _label)) { ClearLabel(); _label = next; }
        if (_label is not { IsDisposed: false } label) return;
        label.SetValueFromProvider(DrawingTextBlock.ForegroundProperty, Foreground, BindableValuePriority.ThemeTrigger, _appearance);
        label.SetValueFromProvider(DrawingTextBlock.LineHeightProperty, (double?)22d, BindableValuePriority.ThemeTrigger, _appearance);
        label.SetValueFromProvider(DrawingTextBlock.TrimmingProperty, MicroSugar.Mxui.Rendering.TextLayoutTrimming.CharacterEllipsis, BindableValuePriority.ThemeTrigger, _appearance);
    }
    protected override Size MeasureOverride(Size constraint) { RefreshLabel(); return base.MeasureOverride(constraint); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == ForegroundProperty) RefreshLabel(); }
    private void ClearLabel()
    {
        if (_label is { IsDisposed: false } label)
        { label.ClearValueFromProvider(DrawingTextBlock.ForegroundProperty, _appearance); label.ClearValueFromProvider(DrawingTextBlock.LineHeightProperty, _appearance); label.ClearValueFromProvider(DrawingTextBlock.TrimmingProperty, _appearance); }
        _label = null;
    }
    protected override void OnDispose() { ClearLabel(); base.OnDispose(); }
}
