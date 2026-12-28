using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.Android.AndroidWindow>>;

namespace MicroSugar.Mxui.Android;

// Standard NativeMenu on Android: the activity's options menu (app bar / overflow menu). Top-level menus become sub
// menus, separators split items into groups (with group dividers on API 28+). MxuiActivity fills the menu; custom hosts
// forward OnPrepareOptionsMenu / OnOptionsItemSelected to AndroidNativeMenu.
public partial class WindowHandler
{
    static void MapNativeMenu(IWindowHandler h, IWindow v)
    {
        if (v is not null) AndroidNativeMenu.SetCurrent(v.NativeMenu);
    }

    static void MapRefreshNativeMenu(IWindowHandler h, IWindow v, object? args)
    {
        if (v is not null) AndroidNativeMenu.SetCurrent(v.NativeMenu);
    }
}

/// <summary>The window's NativeMenu as the activity options menu.</summary>
internal static class AndroidNativeMenu
{
    private static INativeMenu? s_current;
    private static readonly Dictionary<int, ITrayMenuItem> s_items = new();

    internal static void SetCurrent(INativeMenu? menu)
    {
        s_current = menu;
        AndroidContext.CurrentActivity?.InvalidateOptionsMenu();
    }

    /// <summary>Fills the options menu (call from Activity.OnPrepareOptionsMenu); returns whether there is a menu.</summary>
    public static bool Populate(global::Android.Views.IMenu menu)
    {
        menu.Clear();
        s_items.Clear();
        if (s_current is not { } current || current.Items.Count == 0) return false;
        var nextId = 1;
        var group = 0;
        foreach (var item in current.Items)
        {
            if (item is ITrayMenuSeparator) { group++; continue; }
            if (item is not ITrayMenuItem menuItem) continue;
            if (menuItem.Items.Count > 0)
            {
                var sub = menu.AddSubMenu(group, nextId++, 0, new Java.Lang.String(menuItem.Text))!;
                AddChildren(sub, menuItem.Items, ref nextId);
                sub.Item!.SetEnabled(menuItem.IsEnabled);
            }
            else AddLeaf(menu, group, menuItem, ref nextId);
        }
        if (OperatingSystem.IsAndroidVersionAtLeast(28)) menu.SetGroupDividerEnabled(true);
        return true;
    }

    /// <summary>Runs the selected item's command (call from Activity.OnOptionsItemSelected); returns whether handled.</summary>
    public static bool OnItemSelected(global::Android.Views.IMenuItem item)
    {
        if (!s_items.TryGetValue(item.ItemId, out var menuItem)) return false;
        if (menuItem.IsEnabled && menuItem.Command?.CanExecute(null) == true) menuItem.Command.Execute(null);
        return true;
    }

    private static void AddChildren(global::Android.Views.IMenu menu, IEnumerable<ITrayMenuItemBase> items, ref int nextId)
    {
        var group = 0;
        foreach (var item in items)
        {
            if (item is ITrayMenuSeparator) { group++; continue; }
            if (item is not ITrayMenuItem menuItem) throw new NotSupportedException($"Unsupported menu item: {item.GetType().FullName}.");
            if (menuItem.Items.Count > 0)
            {
                // Android menus nest one level only; deeper items are flattened into this submenu.
                AddChildren(menu, menuItem.Items, ref nextId);
                continue;
            }
            AddLeaf(menu, group, menuItem, ref nextId);
        }
        if (OperatingSystem.IsAndroidVersionAtLeast(28)) menu.SetGroupDividerEnabled(true);
    }

    private static void AddLeaf(global::Android.Views.IMenu menu, int group, ITrayMenuItem menuItem, ref int nextId)
    {
        var id = nextId++;
        var native = menu.Add(group, id, 0, new Java.Lang.String(menuItem.Text))!;
        native.SetEnabled(menuItem.IsEnabled && (menuItem.Command?.CanExecute(null) ?? true));
        if (menuItem.IsChecked) { native.SetCheckable(true); native.SetChecked(true); }
        s_items[id] = menuItem;
    }
}
