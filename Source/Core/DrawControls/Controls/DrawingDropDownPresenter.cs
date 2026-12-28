using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Template-owned dropdown structure around borrowed functional parts.
/// Templates project the parts through ContentPresenters; replacing chrome never
/// recreates selection, search, or async-loading state owned by the picker.</summary>
public sealed class DrawingDropDownPresenter : DrawingTemplatedControl
{
    private static readonly BindablePropertyKey<DrawingDropDownPresenter, DrawingElement?> ItemsPresenterKey =
        BindableProperty<DrawingDropDownPresenter, DrawingElement?>.CreateReadOnly(nameof(ItemsPresenter), null);
    public static readonly BindableProperty<DrawingDropDownPresenter, DrawingElement?> ItemsPresenterProperty = ItemsPresenterKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingDropDownPresenter, DrawingElement?> SearchPresenterKey =
        BindableProperty<DrawingDropDownPresenter, DrawingElement?>.CreateReadOnly(nameof(SearchPresenter), null);
    public static readonly BindableProperty<DrawingDropDownPresenter, DrawingElement?> SearchPresenterProperty = SearchPresenterKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingDropDownPresenter, DrawingElement?> EmptyPresenterKey =
        BindableProperty<DrawingDropDownPresenter, DrawingElement?>.CreateReadOnly(nameof(EmptyPresenter), null);
    public static readonly BindableProperty<DrawingDropDownPresenter, DrawingElement?> EmptyPresenterProperty = EmptyPresenterKey.BindableProperty;

    public DrawingElement? ItemsPresenter => GetValue(ItemsPresenterProperty);
    public DrawingElement? SearchPresenter => GetValue(SearchPresenterProperty);
    public DrawingElement? EmptyPresenter => GetValue(EmptyPresenterProperty);

    // Dropdown content sizes to its content (a multi-column cascader keeps its natural width) and is arranged across the
    // popup width, so star tracks in a template stretch list rows to the popup while measuring like Auto.
    protected override Size MeasureOverride(Size constraint)
    {
        var size = base.MeasureOverride(new Size(double.PositiveInfinity, constraint.Height));
        return new Size(Math.Min(size.Width, constraint.Width), size.Height);
    }

    internal void SetItems(DrawingElement part) => SetPart(ItemsPresenterKey, part);
    internal void SetSearch(DrawingElement part) => SetPart(SearchPresenterKey, part);
    internal void SetEmpty(DrawingElement part) => SetPart(EmptyPresenterKey, part);
    private void SetPart(BindablePropertyKey<DrawingDropDownPresenter, DrawingElement?> key, DrawingElement part)
    {
        LogicalOnlyChildren.Add(part);
        SetValue(key, part);
    }
}
