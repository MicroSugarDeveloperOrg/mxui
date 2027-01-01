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
    private static readonly BindableProperty<AntDesignPaginationLayout, double> SpacingMetric = BindableProperty<AntDesignPaginationLayout, double>.Create("PaginationSpacingMetric", 8d, options: BindablePropertyOptions.AffectsMeasure);
    private static readonly BindableProperty<AntDesignPaginationLayout, double> PlatformMinimumProperty =
        BindableProperty<AntDesignPaginationLayout, double>.Create("PaginationPlatformMinimum", 0d, options: BindablePropertyOptions.AffectsMeasure);
    private static readonly AdaptiveValue<double> PlatformMinimum = new(() => 0d,
        new AdaptiveCase<double>(new AdaptiveCondition(platform: AdaptivePlatform.Android), DrawingStyleValueFactory.DynamicResource("antd.touch-target.android")),
        new AdaptiveCase<double>(new AdaptiveCondition(platform: AdaptivePlatform.IOS), DrawingStyleValueFactory.DynamicResource("antd.touch-target.ios")));
    private DrawingPagination? _owner; private bool _updating, _unloaded;
    private DrawingPaginationPresenter? _spacedPages;
    private bool _hasSavedPagesSpacing;
    private double _savedPagesSpacing;
    private readonly object _appearance = new();
    private readonly List<(DrawingElement Element, BindableProperty Property)> _values = new();
    private readonly Func<object?, string> _sizeLabel;
    public AntDesignPaginationLayout()
    {
        SetDynamicResource(ExtentMetric, AntDesignComponentTokens.PaginationItemExtent.Name);
        SetDynamicResource(SmallExtentMetric, AntDesignComponentTokens.PaginationSmallItemExtent.Name);
        SetDynamicResource(PaddingMetric, AntDesignComponentTokens.PaginationItemPadding.Name);
        SetDynamicResource(SpacingMetric, AntDesignComponentTokens.PaginationSpacing.Name);
        BindableValueSubscription.ApplyLocal(this, PlatformMinimumProperty, PlatformMinimum);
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
    private void Clear(DrawingElement element, BindableProperty property)
    {
        if (!element.IsDisposed) element.ClearValueFromProvider(property, _appearance);
    }
    private void RestorePagesSpacing()
    {
        if (_hasSavedPagesSpacing && _spacedPages is { IsDisposed: false } pages)
            pages.Spacing = _savedPagesSpacing;
        _hasSavedPagesSpacing = false;
        _spacedPages = null;
    }
    private void ApplyButtonVisualInset(DrawingButton button, double platformMin, double extent, double spacing)
    {
        if (button.TemplateNameScope is null && !button.IsDisposed) button.ApplyTemplate();
        var container = button.TemplateNameScope?.Find<DrawingElement>("PART_Container");
        var focus = button.TemplateNameScope?.Find<DrawingElement>("PART_FocusAdorner");
        if (platformMin > 0)
        {
            var touchH = Math.Max(platformMin, extent);
            var inset = new Thickness(spacing / 2d, Math.Max(0d, (touchH - extent) / 2d));
            if (container is not null) Set(container, MarginProperty, inset);
            if (focus is not null) Set(focus, MarginProperty, inset);
        }
        else
        {
            if (container is not null) Clear(container, MarginProperty);
            if (focus is not null) Clear(focus, MarginProperty);
        }
    }
    private void ApplyTouchInsets(DrawingPagination owner)
    {
        var platformMin = GetValue(PlatformMinimumProperty);
        var small = PaginationAssist.GetIsSmall(owner) || owner.StyleClasses.Contains("small");
        var extent = GetValue(small ? SmallExtentMetric : ExtentMetric);
        var spacing = GetValue(SpacingMetric);
        var prev = owner.TemplateNameScope?.Find<DrawingButton>("PART_Previous");
        var next = owner.TemplateNameScope?.Find<DrawingButton>("PART_Next");
        if (prev is not null) ApplyButtonVisualInset(prev, platformMin, extent, spacing);
        if (next is not null) ApplyButtonVisualInset(next, platformMin, extent, spacing);
        if (owner.TemplateNameScope?.Find<DrawingPaginationPresenter>("PART_Pages") is { } pages)
            foreach (var child in pages.Children.OfType<DrawingPaginationPageButton>())
                ApplyButtonVisualInset(child, platformMin, extent, spacing);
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
            var small = PaginationAssist.GetIsSmall(owner) || owner.StyleClasses.Contains("small");
            var extent = GetValue(small ? SmallExtentMetric : ExtentMetric);
            var platformMin = GetValue(PlatformMinimumProperty);
            var spacing = GetValue(SpacingMetric);
            var isTouch = platformMin > 0;
            var hitWidth = isTouch ? extent + spacing : extent;
            var hitHeight = isTouch ? Math.Max(platformMin, extent) : extent;
            var prev = owner.TemplateNameScope?.Find<DrawingButton>("PART_Previous");
            var next = owner.TemplateNameScope?.Find<DrawingButton>("PART_Next");
            var pages = owner.TemplateNameScope?.Find<DrawingPaginationPresenter>("PART_Pages");
            if (isTouch)
            {
                if (pages is not null)
                {
                    if (!_hasSavedPagesSpacing || !ReferenceEquals(_spacedPages, pages))
                    {
                        RestorePagesSpacing();
                        _spacedPages = pages;
                        _savedPagesSpacing = pages.Spacing;
                        _hasSavedPagesSpacing = true;
                    }
                    pages.Spacing = 0d;
                }
            }
            else
            {
                RestorePagesSpacing();
            }
            void Visit(IDrawingElement element)
            {
                if (element is DrawingPaginationPageButton page)
                {
                    Set(page, MinWidthProperty, hitWidth);
                    Set(page, HeightProperty, hitHeight);
                    Set(page, DrawingContentControl.PaddingProperty, GetValue(PaddingMetric));
                    ApplyButtonVisualInset(page, platformMin, extent, spacing);
                }
                else if (element is DrawingButton button && (ReferenceEquals(button, prev) || ReferenceEquals(button, next)))
                {
                    Set(button, MinWidthProperty, hitWidth);
                    Set(button, HeightProperty, hitHeight);
                    if (isTouch)
                        Set(button, MarginProperty, ReferenceEquals(button, prev) ? new Thickness(0, 0, -spacing, 0) : new Thickness(-spacing, 0, 0, 0));
                    else
                        Clear(button, MarginProperty);
                    ApplyButtonVisualInset(button, platformMin, extent, spacing);
                }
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
        if (_owner is { IsDisposed: false } owner) ApplyTouchInsets(owner);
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
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (!_updating && (property == PlatformMinimumProperty || property == ExtentMetric || property == SmallExtentMetric || property == PaddingMetric || property == SpacingMetric)) { Update(); InvalidateMeasure(); } }
    private void Disconnect()
    {
        RestorePagesSpacing();
        if (_owner is not null) _owner.PropertyChanged -= Changed; _owner = null;
        var was = _updating; _updating = true;
        try { foreach (var value in _values) if (!value.Element.IsDisposed) value.Element.ClearValueFromProvider(value.Property, _appearance); _values.Clear(); }
        finally { _updating = was; }
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
