using System.ComponentModel;
using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
public static class PaginationAssist
{
    public static readonly BindableProperty<DrawingPagination, bool> IsSmallProperty = BindableProperty<DrawingPagination, bool>.CreateAttached("IsSmall", false, options: BindablePropertyOptions.AffectsMeasure);
    public static bool GetIsSmall(DrawingPagination owner) => owner.GetValue(IsSmallProperty);
    public static void SetIsSmall(DrawingPagination owner, bool value) => owner.SetValue(IsSmallProperty, value);
    public static readonly BindableProperty<DrawingPagination, bool> HideOnSinglePageProperty = DrawingPagination.HideOnSinglePageProperty;
    public static bool GetHideOnSinglePage(DrawingPagination owner) => owner.GetValue(HideOnSinglePageProperty);
    public static void SetHideOnSinglePage(DrawingPagination owner, bool value) => owner.SetValue(HideOnSinglePageProperty, value);
    public static readonly BindableProperty<DrawingPagination, HorizontalAlignment> AlignProperty = BindableProperty<DrawingPagination, HorizontalAlignment>.CreateAttached("PaginationAlign", HorizontalAlignment.Left);
    public static HorizontalAlignment GetAlign(DrawingPagination owner) => owner.GetValue(AlignProperty);
    public static void SetAlign(DrawingPagination owner, HorizontalAlignment value) => owner.SetValue(AlignProperty, value);
}
public sealed class AntDesignPaginationLayout : DrawingWrapPanel
{
    protected override Type? LayoutInkBoundsOwner => typeof(AntDesignPaginationLayout);
    public override Type? ChildClipStateOwner => typeof(AntDesignPaginationLayout);
    private static readonly BindableProperty<AntDesignPaginationLayout, double> ExtentMetric = BindableProperty<AntDesignPaginationLayout, double>.Create("PaginationExtentMetric", 32d, options: BindablePropertyOptions.AffectsMeasure);
    private static readonly BindableProperty<AntDesignPaginationLayout, double> SmallExtentMetric = BindableProperty<AntDesignPaginationLayout, double>.Create("PaginationSmallExtentMetric", 24d, options: BindablePropertyOptions.AffectsMeasure);
    private static readonly BindableProperty<AntDesignPaginationLayout, Thickness> PaddingMetric = BindableProperty<AntDesignPaginationLayout, Thickness>.Create("PaginationPaddingMetric", new Thickness(6, 0), options: BindablePropertyOptions.AffectsMeasure);
    private DrawingPagination? _owner; private bool _updating, _unloaded;
    private readonly object _appearance = new();
    private readonly List<(DrawingElement Element, BindableProperty Property)> _values = new();
    private readonly Func<object?, string> _sizeLabel;
    public AntDesignPaginationLayout()
    {
        SetDynamicResource(ExtentMetric, AntDesignComponentTokens.PaginationItemExtent.Name);
        SetDynamicResource(SmallExtentMetric, AntDesignComponentTokens.PaginationSmallItemExtent.Name);
        SetDynamicResource(PaddingMetric, AntDesignComponentTokens.PaginationItemPadding.Name);
        _sizeLabel = value => DrawingControlText.Get(this, "Pagination.SizeOption", new Dictionary<string, object?> { ["size"] = value });
        Loaded += (_, _) => { _unloaded = false; Connect(); }; Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = IsDisposed || _unloaded ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingPagination;
        if (!ReferenceEquals(owner, _owner)) { Disconnect(); _owner = owner; if (owner is not null) owner.PropertyChanged += Changed; }
        Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (!_updating && (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName is nameof(DrawingPagination.TotalItems)
            or nameof(DrawingPagination.PageCount) or "IsSmall" or "HideOnSinglePage" or "PaginationAlign"))
        { Update(); InvalidateMeasure(); }
    }
    private void Set(DrawingElement element, BindableProperty property, object? value)
    {
        if (!_values.Any(v => ReferenceEquals(v.Element, element) && ReferenceEquals(v.Property, property))) _values.Add((element, property));
        element.SetValueFromProvider(property, value, ReferenceEquals(element, _owner) ? BindableValuePriority.ThemeTrigger : BindableValuePriority.StyleTrigger, _appearance);
    }
    private void Update()
    {
        if (_updating || _owner is not { IsDisposed: false } owner) return; _updating = true;
        try
        {
            using var update = DrawingUpdates.Begin(owner);
            Set(owner, HorizontalAlignmentProperty, PaginationAssist.GetAlign(owner));
            _values.RemoveAll(value => value.Element.IsDisposed);
            Set(owner, DrawingPagination.ShowSizeChangerProperty, owner.TotalItems > 50);
            var small = PaginationAssist.GetIsSmall(owner) || owner.StyleClasses.Contains("small"); var extent = GetValue(small ? SmallExtentMetric : ExtentMetric);
            void Visit(IDrawingElement element)
            {
                if (element is DrawingPaginationPageButton page) { Set(page, MinWidthProperty, extent); Set(page, HeightProperty, extent); Set(page, DrawingContentControl.PaddingProperty, GetValue(PaddingMetric)); }
                else if (element is DrawingButton button && (ReferenceEquals(button, owner.TemplateNameScope?.Find<DrawingButton>("PART_Previous")) || ReferenceEquals(button, owner.TemplateNameScope?.Find<DrawingButton>("PART_Next")))) { Set(button, MinWidthProperty, extent); Set(button, HeightProperty, extent); }
                else if (element is DrawingComboBox sizes && ReferenceEquals(sizes, owner.TemplateNameScope?.Find<DrawingComboBox>("PART_PageSize"))) { Set(sizes, DrawingComboBox.TextSelectorProperty, _sizeLabel); Set(sizes, SelectAssist.SizeProperty, small ? InputSize.Small : InputSize.Medium); }
                else if (element is DrawingNumericUpDown number) Set(number, InputNumberAssist.SizeProperty, small ? InputSize.Small : InputSize.Medium);
                // Only pagination slots need size contributions. Their nested
                // editor/button templates own their own geometry and can be large.
                else if (element is DrawingStack stack)
                    foreach (var child in stack.Children.ToArray()) Visit(child);
            }
            foreach (var child in Children.ToArray()) Visit(child);
        }
        finally { _updating = false; }
    }
    protected override Size MeasureOverride(Size constraint)
    {
        Connect();
        // Button templates contain star tracks. Probe natural widths before wrapping
        // so a previous/next button cannot consume an entire pagination row.
        var horizontal = Orientation == Orientation.Horizontal;
        var limit = horizontal ? constraint.Width : constraint.Height;
        double main = 0, cross = 0, totalCross = 0, maxMain = 0; var count = 0;
        foreach (var child in Children.ToArray())
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, this)) continue;
            child.Measure(ItemWidth > 0 ? ItemWidth : horizontal ? double.PositiveInfinity : constraint.Width,
                ItemHeight > 0 ? ItemHeight : horizontal ? constraint.Height : double.PositiveInfinity);
            var width = ItemWidth > 0 ? ItemWidth : child.DesiredSize.Width;
            var height = ItemHeight > 0 ? ItemHeight : child.DesiredSize.Height;
            var m = horizontal ? width : height; var c = horizontal ? height : width;
            if (count > 0 && main + ItemSpacing + m > limit)
            { maxMain = Math.Max(maxMain, main); totalCross += cross + LineSpacing; main = cross = 0; count = 0; }
            if (count++ > 0) main += ItemSpacing;
            main += m; cross = Math.Max(cross, c);
        }
        maxMain = Math.Max(maxMain, main); totalCross += cross;
        return horizontal ? new Size(maxMain, totalCross) : new Size(totalCross, maxMain);
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (!_updating && (property == ExtentMetric || property == SmallExtentMetric || property == PaddingMetric)) Update(); }
    private void Disconnect()
    {
        if (_owner is not null) _owner.PropertyChanged -= Changed; _owner = null;
        var was = _updating; _updating = true;
        try { foreach (var value in _values) if (!value.Element.IsDisposed) value.Element.ClearValueFromProvider(value.Property, _appearance); _values.Clear(); }
        finally { _updating = was; }
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
