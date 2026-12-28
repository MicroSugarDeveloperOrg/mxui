using UIKit;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<UIKit.UIWindow>>;

namespace MicroSugar.Mxui.iOS;

// Standard NativeMenu on iOS: the iPadOS / Mac Catalyst main menu bar, built through UIMenuBuilder. UIKit asks the
// application delegate (MxuiApplicationDelegate.BuildMenu) for the menu; the window handler records the window's
// NativeMenu and asks the menu system to rebuild. iPhone has no menu bar, so the menu is not shown there.
public partial class WindowHandler
{
    static void MapNativeMenu(IWindowHandler h, IWindow v)
    {
        if (v is not null) iOSNativeMenu.SetCurrent(v.NativeMenu);
    }

    static void MapRefreshNativeMenu(IWindowHandler h, IWindow v, object? args)
    {
        if (v is not null) iOSNativeMenu.SetCurrent(v.NativeMenu);
    }
}

/// <summary>The window's NativeMenu as UIKit main menu content.</summary>
internal static class iOSNativeMenu
{
    private static INativeMenu? s_current;

    internal static void SetCurrent(INativeMenu? menu)
    {
        s_current = menu;
        if (OperatingSystem.IsIOSVersionAtLeast(13)) UIMenuSystem.MainSystem.SetNeedsRebuild();
    }

    /// <summary>Adds the current NativeMenu's menus to the main menu (call from UIResponder.BuildMenu).</summary>
    public static void Build(IUIMenuBuilder builder)
    {
        if (!OperatingSystem.IsIOSVersionAtLeast(13) || builder.System != UIMenuSystem.MainSystem) return;
        if (s_current is not { } menu) return;
        // Each menu goes right after the View menu; inserting in reverse keeps the declared order.
        var anchor = UIMenuIdentifier.View.GetConstant()!;
        foreach (var top in menu.Items.OfType<ITrayMenuItem>().Reverse())
            builder.InsertSiblingMenuAfter(UIMenu.Create(top.Text, null, UIMenuIdentifier.None, 0, CreateChildren(top.Items)), anchor);
    }

    private static UIMenuElement[] CreateChildren(IEnumerable<ITrayMenuItemBase> items)
    {
        // UIKit has no separator element: entries between separators become inline (divided) groups.
        var groups = new List<List<UIMenuElement>> { new() };
        foreach (var item in items)
        {
            if (item is ITrayMenuSeparator) { if (groups[^1].Count > 0) groups.Add(new()); continue; }
            if (item is not ITrayMenuItem menuItem) throw new NotSupportedException($"Unsupported menu item: {item.GetType().FullName}.");
            groups[^1].Add(CreateElement(menuItem));
        }
        if (groups[^1].Count == 0) groups.RemoveAt(groups.Count - 1);
        if (groups.Count <= 1) return groups.Count == 0 ? [] : groups[0].ToArray();
        return groups.Select(g => (UIMenuElement)UIMenu.Create(string.Empty, null, UIMenuIdentifier.None, UIMenuOptions.DisplayInline, g.ToArray())).ToArray();
    }

    private static UIMenuElement CreateElement(ITrayMenuItem item)
    {
        if (item.Items.Count > 0) return UIMenu.Create(item.Text, null, UIMenuIdentifier.None, 0, CreateChildren(item.Items));
        var action = UIAction.Create(item.Text, null, null, _ =>
        {
            if (item.IsEnabled && item.Command?.CanExecute(null) == true) item.Command.Execute(null);
        });
        if (!(item.IsEnabled && (item.Command?.CanExecute(null) ?? true))) action.Attributes = UIMenuElementAttributes.Disabled;
        if (item.IsChecked) action.State = UIMenuElementState.On;
        return action;
    }
}
