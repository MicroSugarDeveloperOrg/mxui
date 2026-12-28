using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.DrawControls;
public enum DrawingMenuOpenTrigger { Click, Hover }
public enum DrawingMenuMode { Horizontal, Vertical, Inline }
public partial class DrawingMenu
{
    public static readonly BindableProperty<DrawingMenu, DrawingMenuOpenTrigger> SubMenuTriggerProperty = BindableProperty<DrawingMenu, DrawingMenuOpenTrigger>.Create(nameof(SubMenuTrigger), DrawingMenuOpenTrigger.Click, validateValue: static (_, v) => v is DrawingMenuOpenTrigger.Click or DrawingMenuOpenTrigger.Hover);
    public DrawingMenuOpenTrigger SubMenuTrigger { get => GetValue(SubMenuTriggerProperty); set => SetValue(SubMenuTriggerProperty, value); }
    public static readonly BindableProperty<DrawingMenu, DrawingMenuMode> ModeProperty = BindableProperty<DrawingMenu, DrawingMenuMode>.Create(nameof(Mode), DrawingMenuMode.Horizontal, validateValue: static (_, v) => v is DrawingMenuMode.Horizontal or DrawingMenuMode.Vertical or DrawingMenuMode.Inline, propertyChanged: static (m, _, _) => m.Close(false), options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsInputPolicy);
    public static readonly BindableProperty<DrawingMenu, PopupPlacement?> SubMenuPlacementProperty = BindableProperty<DrawingMenu, PopupPlacement?>.Create(nameof(SubMenuPlacement), null, validateValue: static (_, v) => v is null or PopupPlacement.Left or PopupPlacement.Right or PopupPlacement.Top or PopupPlacement.Bottom, propertyChanged: static (m, _, _) => m.Close(false));
    public PopupPlacement? SubMenuPlacement { get => GetValue(SubMenuPlacementProperty); set => SetValue(SubMenuPlacementProperty, value); }
    public static readonly BindableProperty<DrawingMenu, bool> IsInlineCollapsedProperty = BindableProperty<DrawingMenu, bool>.Create(nameof(IsInlineCollapsed), false, propertyChanged: static (m, _, _) => m.Close(false), defaultBindingMode: BindingMode.TwoWay, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingMenu, bool> IsNavigationEnabledProperty = BindableProperty<DrawingMenu, bool>.Create(nameof(IsNavigationEnabled), false);
    public static readonly BindableProperty<DrawingMenu, object?> SelectedKeyProperty = BindableProperty<DrawingMenu, object?>.Create(nameof(SelectedKey), null, defaultBindingMode: BindingMode.TwoWay);
    public DrawingMenuMode Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public bool IsInlineCollapsed { get => GetValue(IsInlineCollapsedProperty); set => SetValue(IsInlineCollapsedProperty, value); }
    public bool IsNavigationEnabled { get => GetValue(IsNavigationEnabledProperty); set => SetValue(IsNavigationEnabledProperty, value); }
    public object? SelectedKey { get => GetValue(SelectedKeyProperty); set => SetValue(SelectedKeyProperty, value); }
    public static readonly BindableProperty<DrawingMenu, bool> IsOverflowEnabledProperty = BindableProperty<DrawingMenu, bool>.Create(nameof(IsOverflowEnabled), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingMenu, bool> IsOverflowOpenProperty = BindableProperty<DrawingMenu, bool>.Create(nameof(IsOverflowOpen), false, defaultBindingMode: BindingMode.TwoWay);
    public bool IsOverflowEnabled { get => GetValue(IsOverflowEnabledProperty); set => SetValue(IsOverflowEnabledProperty, value); }
    public bool IsOverflowOpen { get => GetValue(IsOverflowOpenProperty); set => SetValue(IsOverflowOpenProperty, value); }
    internal bool UsesInlineChildren => Mode == DrawingMenuMode.Inline && !IsInlineCollapsed;
    internal IEnumerable<DrawingMenuItem> VisibleNavigationItems()
    {
        foreach (var node in Items.OfType<DrawingMenuItem>())
            foreach (var item in Visible(node)) yield return item;
        IEnumerable<DrawingMenuItem> Visible(DrawingMenuItem item)
        {
            if (!item.IsVisible || item.IsDisposed) yield break;
            if (!item.IsGroupHeader) yield return item;
            if (item.IsGroupHeader || UsesInlineChildren && item.IsExpanded)
                foreach (var child in item.Items.OfType<DrawingMenuItem>()) foreach (var descendant in Visible(child)) yield return descendant;
        }
    }
    internal bool HandleNavigationKey(DrawingMenuItem item, KeyEventArgs args, Key action)
    {
        if (args.Handled || args.IsComposing || args.Modifiers != ModifierKeys.None || Mode == DrawingMenuMode.Horizontal) return false;
        var key = DrawingFlowLayout.LogicalKey(item, action);
        if (key is Key.Up or Key.Down or Key.Home or Key.End && (UsesInlineChildren || item.IsTopLevel))
        {
            var items = VisibleNavigationItems().Where(DrawingMenuNavigation.Usable).ToArray(); if (items.Length == 0) return true;
            var index = Array.IndexOf(items, item);
            var next = key == Key.Home ? 0 : key == Key.End ? items.Length - 1 : (index + (key == Key.Up ? -1 : 1) + items.Length) % items.Length;
            items[next].Focus(); return true;
        }
        if (key == Key.Right && item.HasSubMenu) { item.OpenSubMenu(); return true; }
        if (UsesInlineChildren && key == Key.Left)
        {
            if (item.HasSubMenu && item.IsExpanded) item.IsExpanded = false;
            else if (DrawingMenuNavigation.NavigationParent(item) is DrawingMenuItem parent) parent.Focus();
            return true;
        }
        return false;
    }
}
public partial class DrawingMenuItem
{
    // Disclosure is temporary. Preserve the caller's values while a branch
    // is hidden or its row is retiring from the active presentation.
    private bool IsMenuItemExposed => !IsGroupHeader && IsInlineDisclosureVisible;
    public override bool Focusable
    {
        get => base.Focusable && IsMenuItemExposed;
        set => base.Focusable = value;
    }
    public override bool IsSemanticVisible
    {
        get => base.IsSemanticVisible && IsMenuItemExposed;
        set => base.IsSemanticVisible = value;
    }
    public static readonly BindableProperty<DrawingMenuItem, bool> IsGroupHeaderProperty = BindableProperty<DrawingMenuItem, bool>.Create(nameof(IsGroupHeader), false, propertyChanged: static (item, _, _) => { item.CloseSubMenu(); item.RefreshMenuState(); }, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingMenuItem, PopupPlacement?> SubMenuPlacementProperty = BindableProperty<DrawingMenuItem, PopupPlacement?>.Create(nameof(SubMenuPlacement), null, validateValue: static (_, v) => v is null or PopupPlacement.Left or PopupPlacement.Right or PopupPlacement.Top or PopupPlacement.Bottom, propertyChanged: static (item, _, _) => item.CloseSubMenu());
    public bool IsGroupHeader { get => GetValue(IsGroupHeaderProperty); set => SetValue(IsGroupHeaderProperty, value); }
    public PopupPlacement? SubMenuPlacement { get => GetValue(SubMenuPlacementProperty); set => SetValue(SubMenuPlacementProperty, value); }
    internal bool IsInlineDisclosureVisible
    {
        get
        {
            // Retained exit rows no longer belong to this presentation's active
            // navigation set. A popup borrowing them has its own active context.
            if (VisualParent is DrawingMenuPresenter presenter && presenter.IsRetiringItem(this)) return false;
            if (!UsesInlineChildren) return true;
            for (var parent = LogicalParent; parent is DrawingMenuItem node; parent = parent.LogicalParent)
                if (!node.IsVisible || !node.IsGroupHeader && !node.IsExpanded) return false;
            return true;
        }
    }
    public override bool IsInputEnabled => IsInlineDisclosureVisible && base.IsInputEnabled;
    public override bool IsEnabledEffective => !IsGroupHeader && base.IsEnabledEffective;
    private static readonly BindablePropertyKey<DrawingMenuItem, bool> InOverflowKey = BindableProperty<DrawingMenuItem, bool>.CreateReadOnly(nameof(IsInOverflow), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingMenuItem, bool> IsInOverflowProperty = InOverflowKey.BindableProperty;
    public bool IsInOverflow => GetValue(IsInOverflowProperty);
    internal void SetInOverflow(bool value) { if (IsDisposed || value == IsInOverflow) return; CloseSubMenu(); SetValue(InOverflowKey, value); RefreshMenuState(); SetValue(PresentationModeKey, value ? DrawingMenuMode.Vertical : NavigationMenu?.Mode ?? DrawingMenuMode.Horizontal); }
    public DrawingMenu? NavigationMenu => DrawingMenuNavigation.Root(this) as DrawingMenu;
    internal bool UsesInlineChildren => NavigationMenu?.UsesInlineChildren == true;
    public static readonly BindableProperty<DrawingMenuItem, object?> KeyProperty = BindableProperty<DrawingMenuItem, object?>.Create(nameof(Key), null);
    public static readonly BindableProperty<DrawingMenuItem, bool> IsExpandedProperty = BindableProperty<DrawingMenuItem, bool>.Create(nameof(IsExpanded), false, defaultBindingMode: BindingMode.TwoWay, options: BindablePropertyOptions.AffectsMeasure);
    private static readonly BindablePropertyKey<DrawingMenuItem, bool> NavigationSelectedKey = BindableProperty<DrawingMenuItem, bool>.CreateReadOnly(nameof(IsNavigationSelected), false);
    public static readonly BindableProperty<DrawingMenuItem, bool> IsNavigationSelectedProperty = NavigationSelectedKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingMenuItem, bool> SelectedDescendantKey = BindableProperty<DrawingMenuItem, bool>.CreateReadOnly(nameof(HasSelectedDescendant), false);
    public static readonly BindableProperty<DrawingMenuItem, bool> HasSelectedDescendantProperty = SelectedDescendantKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingMenuItem, DrawingMenuMode> PresentationModeKey = BindableProperty<DrawingMenuItem, DrawingMenuMode>.CreateReadOnly(nameof(PresentationMode), DrawingMenuMode.Horizontal, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingMenuItem, DrawingMenuMode> PresentationModeProperty = PresentationModeKey.BindableProperty;
    public object? Key { get => GetValue(KeyProperty); set => SetValue(KeyProperty, value); }
    public bool IsExpanded { get => GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }
    public bool IsNavigationSelected => GetValue(IsNavigationSelectedProperty);
    public bool HasSelectedDescendant => GetValue(HasSelectedDescendantProperty);
    public DrawingMenuMode PresentationMode => GetValue(PresentationModeProperty);
    internal void SetNavigationState(bool selected, bool descendant, DrawingMenuMode mode)
    { SetValue(NavigationSelectedKey, selected); SetValue(SelectedDescendantKey, descendant); SetValue(PresentationModeKey, IsInOverflow ? DrawingMenuMode.Vertical : mode); }
}
