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
    private DrawingMenu? _menu;
    private bool _unloaded;
    private DrawingMenuItem? _tipOwner;
    private readonly object _tipAppearance = new();
    private void ClearTip()
    { if (_tipOwner is { IsDisposed: false }) _tipOwner.ClearValueFromProvider(DrawingToolTip.TipProperty, _tipAppearance); _tipOwner = null; }
    public AntDesignMenuItemLayout()
    { SetDynamicResource(SlotGapProperty, AntDesignComponentTokens.MenuSlotGap.Name); ClipToBounds = true; Loaded += (_, _) => { _unloaded = false; Connect(); }; Unloaded += (_, _) => { _unloaded = true; Disconnect(); }; }
    private void Connect()
    {
        var menu = !_unloaded && !IsDisposed && VisualRoot is not null ? Owner?.NavigationMenu : null;
        if (ReferenceEquals(menu, _menu)) { ConnectCollapse(); return; }
        Disconnect(); _menu = menu; if (menu is not null) menu.PropertyChanged += MenuChanged;
        ConnectCollapse();
        InvalidateMeasure();
    }
    private void MenuChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DrawingMenu.Mode) or nameof(DrawingMenu.IsInlineCollapsed) or "InlineIndent" or "GroupIndent") { InvalidateMeasure(); InvalidateArrange(); }
    }
    private void Disconnect() { DisconnectCollapse(); ClearTip(); if (_menu is not null) _menu.PropertyChanged -= MenuChanged; _menu = null; }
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
