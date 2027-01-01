using System.ComponentModel;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Theme-only slot geometry. Menu ownership, expansion, selection and keyboard input stay in Core.</summary>
public sealed partial class AntDesignMenuItemLayout : DrawingPanel, IDrawingInputPolicyTracking
{
    public Type InputPolicyStateOwner => typeof(AntDesignMenuItemLayout);
    public static readonly BindableProperty<AntDesignMenuItemLayout, double> SlotGapProperty = BindableProperty<AntDesignMenuItemLayout, double>.Create(nameof(SlotGap), 8d, validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsMeasure);
    public double SlotGap { get => GetValue(SlotGapProperty); set => SetValue(SlotGapProperty, value); }
    private static readonly BindableProperty<AntDesignMenuItemLayout, double> PlatformMinimumProperty =
        BindableProperty<AntDesignMenuItemLayout, double>.Create("MenuItemPlatformMinimum", 0d,
            propertyChanged: static (layout, _, _) => layout.OnTouchMetricChanged(), options: BindablePropertyOptions.AffectsMeasure);
    private static readonly AdaptiveValue<double> PlatformMinimum = new(() => 0d,
        new AdaptiveCase<double>(new AdaptiveCondition(platform: AdaptivePlatform.Android), DrawingStyleValueFactory.DynamicResource("antd.touch-target.android")),
        new AdaptiveCase<double>(new AdaptiveCondition(platform: AdaptivePlatform.IOS), DrawingStyleValueFactory.DynamicResource("antd.touch-target.ios")));
    private static readonly BindableProperty<AntDesignMenuItemLayout, double> ItemHeightMetricProperty =
        BindableProperty<AntDesignMenuItemLayout, double>.Create("MenuItemHeightMetric", 40d,
            propertyChanged: static (layout, _, _) => layout.OnTouchMetricChanged(), options: BindablePropertyOptions.AffectsMeasure);
    private DrawingMenu? _menu;
    private DrawingMenuItem? _minHeightOwner;
    private bool _unloaded;
    private DrawingMenuItem? _tipOwner;
    private readonly object _tipAppearance = new();
    private readonly object _minHeightAppearance = new();
    private void ClearTip()
    { if (_tipOwner is { IsDisposed: false }) _tipOwner.ClearValueFromProvider(DrawingToolTip.TipProperty, _tipAppearance); _tipOwner = null; }
    private void ClearTouchMinHeight()
    {
        if (_minHeightOwner is { } item)
        {
            item.PropertyChanged -= ItemChanged;
            if (!item.IsDisposed) item.ClearValueFromProvider(MinHeightProperty, _minHeightAppearance);
        }
        _minHeightOwner = null;
    }
    private void ItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Height) or nameof(DrawingMenuItem.PresentationMode) or nameof(DrawingMenuItem.IsGroupHeader))
        { UpdateTouchMinHeight(); InvalidateMeasure(); }
    }
    private void UpdateTouchMinHeight()
    {
        var owner = !_unloaded && !IsDisposed ? Owner : null;
        if (!ReferenceEquals(owner, _minHeightOwner))
        {
            ClearTouchMinHeight();
            _minHeightOwner = owner;
            if (owner is not null) owner.PropertyChanged += ItemChanged;
        }
        if (owner is null || owner.IsDisposed) return;
        var platformMin = GetValue(PlatformMinimumProperty);
        var explicitHeight = owner.Height >= 0 && !double.IsInfinity(owner.Height);
        if (platformMin <= 0 || explicitHeight || owner.IsGroupHeader || owner.PresentationMode == DrawingMenuMode.Horizontal)
        {
            owner.ClearValueFromProvider(MinHeightProperty, _minHeightAppearance);
            return;
        }
        var baseMin = GetValue(ItemHeightMetricProperty);
        owner.SetValueFromProvider(MinHeightProperty, Math.Max(platformMin, baseMin), BindableValuePriority.ThemeTrigger, _minHeightAppearance);
    }
    public AntDesignMenuItemLayout()
    {
        SetDynamicResource(SlotGapProperty, AntDesignComponentTokens.MenuSlotGap.Name);
        SetDynamicResource(ItemHeightMetricProperty, AntDesignComponentTokens.MenuItemHeight.Name);
        BindableValueSubscription.ApplyLocal(this, PlatformMinimumProperty, PlatformMinimum);
        ClipToBounds = true;
        Loaded += (_, _) => { _unloaded = false; Connect(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    private void OnTouchMetricChanged()
    {
        UpdateTouchMinHeight();
        InvalidateMeasure();
    }
    private void Connect()
    {
        UpdateTouchMinHeight();
        var menu = !_unloaded && !IsDisposed && VisualRoot is not null ? Owner?.NavigationMenu : null;
        if (ReferenceEquals(menu, _menu)) { ConnectCollapse(); return; }
        DisconnectMenu(); _menu = menu; if (menu is not null) menu.PropertyChanged += MenuChanged;
        ConnectCollapse();
        InvalidateMeasure();
    }
    private void MenuChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DrawingMenu.Mode) or nameof(DrawingMenu.IsInlineCollapsed) or "InlineIndent" or "GroupIndent") { UpdateTouchMinHeight(); InvalidateMeasure(); InvalidateArrange(); }
    }
    private void DisconnectMenu() { DisconnectCollapse(); ClearTip(); if (_menu is not null) _menu.PropertyChanged -= MenuChanged; _menu = null; }
    private void Disconnect() { ClearTouchMinHeight(); DisconnectMenu(); }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { ClearTip(); base.OnVisualRootChanged(e); Connect(); }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
    private DrawingMenuItem? Owner => DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingMenuItem;
    private bool Collapsed => Owner is { IsTopLevel: true, NavigationMenu: { Mode: DrawingMenuMode.Inline, IsInlineCollapsed: true } };
    private double Indent
    {
        get
        {
            if (Owner?.NavigationMenu is not { Mode: DrawingMenuMode.Inline } menu) return 0;
            double indent = 0;
            for (var p = Owner.LogicalParent; p is DrawingMenuItem node; p = p.LogicalParent)
                indent += node.IsGroupHeader ? MenuAssist.GetGroupIndent(menu) : MenuAssist.GetInlineIndent(menu);
            return indent;
        }
    }
    protected override Size MeasureOverride(Size constraint)
    {
        double w = Indent * (1 - CollapseProgress), h = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            // Arrange gives unused slots zero width and height. Measuring their
            // declared chrome unbounded first alternates two constraints on every
            // layout pass, including check/gesture parts which never contribute ink.
            if (SlotWidth(i, 1) == 0) { child.Measure(0, 0); continue; }
            child.Measure(double.PositiveInfinity, constraint.Height);
            var width = SlotWidth(i, child.DesiredSize.Width);
            if (width > 0) { w += width + SlotGap; h = Math.Max(h, child.DesiredSize.Height); }
        }
        return new Size(Math.Min(constraint.Width, Math.Max(0, w - SlotGap)), h);
    }
    private double SlotWidth(int index, double measured)
    {
        var owner = Owner; if (owner is null) return measured;
        if (owner.IsGroupHeader && index != 2) return 0;
        if (CollapseProgress >= 1) return index == 1 ? (owner.Icon is null ? 24 : 16) : 0;
        return index switch { 0 => owner.ToggleType == MenuItemToggleType.None ? 0 : 16, 1 => owner.Icon is null ? CollapseProgress > 0 ? 24 : 0 : 16,
            3 => string.IsNullOrEmpty(owner.InputGesture) ? 0 : measured,
            4 => !owner.HasSubMenu || owner.IsTopLevel && owner.PresentationMode == DrawingMenuMode.Horizontal ? 0 : 12, _ => measured };
    }
    protected override void ArrangeOverride(Size size)
    {
        var owner = Owner;
        if (!ReferenceEquals(owner, _tipOwner)) { ClearTip(); _tipOwner = owner; }
        if (owner is not null)
        {
            if (Collapsed) owner.SetValueFromProvider(DrawingToolTip.TipProperty, owner.SemanticName, BindableValuePriority.ThemeTrigger, _tipAppearance);
            else owner.ClearValueFromProvider(DrawingToolTip.TipProperty, _tipAppearance);
        }
        var progress = CollapseProgress;
        if (progress == 0 && !Collapsed) _expandedWidth = size.Width;
        var x = Indent; var rtl = DrawingFlowLayout.IsRightToLeft(this);
        double reserved = 0; for (var i = 0; i < Children.Count; i++) if (i != 2 && !(i == 1 && owner?.Icon is null)) { var width = SlotWidth(i, Children[i].DesiredSize.Width); if (width > 0) reserved += width + SlotGap; }
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i]; var width = SlotWidth(i, child.DesiredSize.Width);
            if (progress < 1 && i == 2) width = Math.Max(0, Math.Max(size.Width, _expandedWidth) - Indent - reserved);
            var left = i == 1 ? x + ((size.Width - width) / 2 - x) * progress : x + SlotGap * progress;
            child.Arrange(new Rect(left, 0, width, width > 0 ? size.Height : 0));
            if (width > 0 && !(i == 1 && owner?.Icon is null)) x += width + SlotGap;
        }
        ApplyCollapseAppearance();
        if (Children.Count > 4 && Children[4] is DrawingTextBlock arrow && owner is not null)
        {
            var nextArrow = owner.NavigationMenu is { Mode: DrawingMenuMode.Inline, IsInlineCollapsed: false } ? owner.IsExpanded ? "⌃" : "⌄" : (owner.SubMenuPlacement ?? owner.NavigationMenu?.SubMenuPlacement) == PopupPlacement.Left ? (rtl ? "›" : "‹") : rtl ? "‹" : "›";
            if (!string.Equals(arrow.Text, nextArrow, StringComparison.Ordinal)) arrow.Text = nextArrow;
        }
        if (Children.Count > 1 && Children[1] is DrawingContentPresenter icon && owner is not null)
        {
            object? nextIcon = (Collapsed || progress > 0) && owner.Icon is null
                ? owner.Header is string headerText
                    ? headerText.TrimStart('_') is { Length: > 0 } trimmed ? trimmed.Substring(0, 1) : string.Empty
                    : null
                : owner.Icon;
            if (!Equals(icon.Content, nextIcon)) icon.Content = nextIcon;
        }
    }
}
