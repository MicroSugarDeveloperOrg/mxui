using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard ItemContainerTheme for ContextMenu / MenuFlyout: the control theme of the menu's top-level items. Applied to
// items without their own theme when it is set and again before each opening (items added later); an item keeps a theme
// it was given explicitly. Unset (default) costs nothing: no Opening subscription.
public partial class DrawingContextMenu
{
    public static readonly BindableProperty<DrawingContextMenu, DrawingControlTheme?> ItemContainerThemeProperty =
        BindableProperty<DrawingContextMenu, DrawingControlTheme?>.Create(nameof(ItemContainerTheme), null,
            propertyChanged: static (menu, old, theme) => menu.ItemContainerThemeChanged(old, theme));
    /// <summary>Control theme for the menu's top-level items (items with their own theme keep it).</summary>
    public DrawingControlTheme? ItemContainerTheme { get => GetValue(ItemContainerThemeProperty); set => SetValue(ItemContainerThemeProperty, value); }

    private bool _themesItemsOnOpening;
    private void ItemContainerThemeChanged(DrawingControlTheme? old, DrawingControlTheme? theme)
    {
        if (theme is not null && !_themesItemsOnOpening) { _themesItemsOnOpening = true; Opening += (_, _) => ApplyItemContainerTheme(null); }
        ApplyItemContainerTheme(old);
    }
    private void ApplyItemContainerTheme(DrawingControlTheme? replaced)
    {
        var theme = ItemContainerTheme;
        foreach (var element in Items)
            if (element is DrawingMenuItem { IsDisposed: false } item && (item.Theme is null || replaced is not null && ReferenceEquals(item.Theme, replaced)))
                item.Theme = theme;
    }
}
