using AppKit;
using Foundation;
using ObjCRuntime;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<AppKit.NSWindow>>;

namespace MicroSugar.Mxui.macOS;

// Standard NativeMenu on macOS: the application's main menu bar (NSApplication.MainMenu). The menu bar is app-wide, so
// the window's menu is installed while the window is key; the first (application) menu of the original main menu is
// kept in front of the window's menus, and a key window without a NativeMenu restores the original main menu.
public partial class WindowHandler
{
    private static NSMenu? s_originalMainMenu;
    private static bool s_originalCaptured;
    private NSMenu? _nativeMainMenu;

    static void MapNativeMenu(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null) handler.RebuildNativeMenu(v.NativeMenu);
    }

    static void MapRefreshNativeMenu(IWindowHandler h, IWindow v, object? args)
    {
        if (h is WindowHandler handler && v is not null) handler.RebuildNativeMenu(v.NativeMenu);
    }

    void RebuildNativeMenu(INativeMenu? menu)
    {
        CaptureOriginalMainMenu();
        var old = _nativeMainMenu;
        _nativeMainMenu = menu is null || menu.Items.Count == 0 ? null : BuildMainMenu(menu);
        if (PlatformView?.View is NSWindow { IsKeyWindow: true }) InstallNativeMenu();
        if (old is not null && !ReferenceEquals(NSApplication.SharedApplication.MainMenu, old)) old.Dispose();
    }

    /// <summary>Called when the window becomes key: show its menu, or the application's original one.</summary>
    internal void InstallNativeMenu()
    {
        CaptureOriginalMainMenu();
        var target = _nativeMainMenu ?? s_originalMainMenu;
        if (target is not null && !ReferenceEquals(NSApplication.SharedApplication.MainMenu, target))
            NSApplication.SharedApplication.MainMenu = target;
    }

    static void CaptureOriginalMainMenu()
    {
        if (s_originalCaptured) return;
        s_originalCaptured = true;
        s_originalMainMenu = NSApplication.SharedApplication.MainMenu is { Count: > 0 } original
            ? original
            : BuildDefaultMainMenu();
    }

    private static NSMenu BuildDefaultMainMenu()
    {
        var name = NSBundle.MainBundle.ObjectForInfoDictionary("CFBundleDisplayName")?.ToString()
            ?? NSProcessInfo.ProcessInfo.ProcessName;
        var applicationMenu = new NSMenu(name);
        applicationMenu.AddItem(new NSMenuItem($"About {name}", new Selector("orderFrontStandardAboutPanel:"), ""));
        applicationMenu.AddItem(NSMenuItem.SeparatorItem);
        applicationMenu.AddItem(new NSMenuItem($"Hide {name}", new Selector("hide:"), "h"));
        applicationMenu.AddItem(NSMenuItem.SeparatorItem);
        applicationMenu.AddItem(new NSMenuItem($"Quit {name}", new Selector("terminate:"), "q"));
        var fileMenu = new NSMenu("File");
        fileMenu.AddItem(new NSMenuItem("Close Window", new Selector("performClose:"), "w"));
        var main = new NSMenu();
        main.AddItem(new NSMenuItem(name) { Submenu = applicationMenu });
        main.AddItem(new NSMenuItem(fileMenu.Title) { Submenu = fileMenu });
        return main;
    }

    static NSMenu BuildMainMenu(INativeMenu menu)
    {
        var main = new NSMenu { AutoEnablesItems = false };
        // Keep the application menu (About / Hide / Quit ...) as the first menu, as macOS expects.
        if (s_originalMainMenu is { Count: > 0 } original && original.ItemAt(0) is { } appItem)
        {
            var appMenu = new NSMenuItem(appItem.Title) { Submenu = appItem.Submenu?.Copy() as NSMenu };
            main.AddItem(appMenu);
        }
        foreach (var item in menu.Items)
        {
            if (item is not ITrayMenuItem menuItem) continue; // separators have no meaning at the menu bar level
            var top = new NSMenuItem(menuItem.Text) { Enabled = menuItem.IsEnabled };
            var submenu = new NSMenu(menuItem.Text) { AutoEnablesItems = false };
            foreach (var child in menuItem.Items) submenu.AddItem(CreateMenuItem(child));
            top.Submenu = submenu;
            main.AddItem(top);
        }
        return main;
    }

    /// <summary>Standard NativeDock.Menu as the dock menu (items and submenus, as in window menus).</summary>
    internal static NSMenu BuildDockMenu(INativeMenu menu)
    {
        var dock = new NSMenu { AutoEnablesItems = false };
        foreach (var item in menu.Items) dock.AddItem(CreateMenuItem(item));
        return dock;
    }

    static NSMenuItem CreateMenuItem(ITrayMenuItemBase item)
    {
        if (item is ITrayMenuSeparator) return NSMenuItem.SeparatorItem;
        if (item is not ITrayMenuItem menuItem) throw new NotSupportedException($"Unsupported menu item: {item.GetType().FullName}.");
        var native = new NSMenuItem(menuItem.Text, (_, _) =>
        {
            if (menuItem.IsEnabled && menuItem.Command?.CanExecute(null) == true) menuItem.Command.Execute(null);
        })
        {
            Enabled = menuItem.IsEnabled && (menuItem.Command?.CanExecute(null) ?? true),
            State = menuItem.IsChecked ? NSCellStateValue.On : NSCellStateValue.Off,
        };
        if (menuItem.Items.Count > 0)
        {
            var submenu = new NSMenu(menuItem.Text) { AutoEnablesItems = false };
            foreach (var child in menuItem.Items) submenu.AddItem(CreateMenuItem(child));
            native.Submenu = submenu;
        }
        return native;
    }
}
