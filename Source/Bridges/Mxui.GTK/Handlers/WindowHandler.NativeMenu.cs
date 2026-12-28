using MicroSugar.Mxui.GTK.Native.Gtk;
using GtkWindow = MicroSugar.Mxui.GTK.Native.Gtk.Window;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Native.Gtk.Window>>;

namespace MicroSugar.Mxui.GTK;

// Standard NativeMenu on GTK3: a native Gtk.MenuBar above the content. A vertical box (menu bar, then the content
// host) takes the host's place as the overlay's main child, keeping its top margin,
// and the menu bar height is excluded from the client height reported to Core.
public partial class WindowHandler
{
    private Box? _menuBox;
    private Native.Gtk.MenuShell? _menuBar;

    static void MapNativeMenu(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyNativeMenu(v.NativeMenu);
    }

    static void MapRefreshNativeMenu(IWindowHandler h, IWindow v, object? args)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyNativeMenu(v.NativeMenu);
    }

    /// <summary>Device-pixel height taken by the menu bar (0 without a menu).</summary>
    int MenuBandDevice() => _menuBar is { } bar && bar.Visible ? Math.Max(bar.AllocatedHeight, 0) : 0;

    void ApplyNativeMenu(INativeMenu? menu)
    {
        if (GetWindow(this) is not GtkWindow window) return;
        if (menu is null || menu.Items.Count == 0) { RemoveNativeMenu(window); return; }
        var host = _contentHost ??= new Layout();
        if (_menuBox is null)
        {
            var bar = new Native.Gtk.MenuShell(true);
            _menuBar = bar;
            bar.Connect("destroy", () =>
            {
                if (ReferenceEquals(_menuBar, bar)) _menuBar = null;
                bar.Dispose();
            }, GtkPeers.Report);
            Native.Callbacks.ConnectWithArgument(bar.Handle, "size-allocate",
                new Native.Callbacks.Operation((_, _) =>
                {
                    if (VirtualView is IWindow v && GetWindow(this) is GtkWindow w) SyncClientSize(v, w);
                }, GtkPeers.Report));
            _menuBox = new Native.Gtk.Box(true, 0);
            _menuBox.Connect("destroy", _menuBox.Dispose, GtkPeers.Report);
            Native.Abi.gtk_widget_set_margin_top(_menuBox.Handle, Native.Abi.gtk_widget_get_margin_top(host.Handle));
            Native.Abi.gtk_widget_set_margin_top(host.Handle, 0);
            GtkPeers.RemoveFromParent(host);
            Native.Abi.gtk_box_pack_start(_menuBox.Handle, bar.Handle, 0, 0, 0);
            Native.Abi.gtk_box_pack_start(_menuBox.Handle, host.Handle, 1, 1, 0);
            ContentOverlay(window).Add(_menuBox.Handle);
            Native.Abi.gtk_widget_show_all(_menuBox.Handle);
        }
        _menuBar!.Clear();
        foreach (var item in menu.Items) AppendMenuItem(_menuBar, item);
        _menuBar.ShowAll();
        if (VirtualView is IWindow view) SyncClientSize(view, window);
    }

    void RemoveNativeMenu(GtkWindow window)
    {
        if (_menuBox is not { } box) return;
        var host = _contentHost;
        if (host is not null) { Native.Abi.gtk_container_remove(box.Handle, host.Handle); Native.Abi.gtk_widget_set_margin_top(host.Handle, Native.Abi.gtk_widget_get_margin_top(box.Handle)); }
        GtkPeers.RemoveFromParent(box);
        if (host is not null) { ContentOverlay(window).Add(host.Handle); Native.Abi.gtk_widget_show_all(host.Handle); }
        Native.Abi.gtk_widget_destroy(box.Handle);
        _menuBox = null; _menuBar = null;
        if (VirtualView is IWindow view) SyncClientSize(view, window);
    }

    private static void AppendMenuItem(Native.Gtk.MenuShell parent, ITrayMenuItemBase item)
    {
        if (item is ITrayMenuSeparator) { parent.AppendSeparator(); return; }
        if (item is not ITrayMenuItem menuItem) throw new NotSupportedException($"Unsupported menu item: {item.GetType().FullName}.");
        bool enabled = menuItem.IsEnabled && (menuItem.Command?.CanExecute(null) ?? true);
        using var submenu = menuItem.Items.Count > 0 ? new Native.Gtk.MenuShell(false) : null;
        if (submenu != null)
            foreach (var child in menuItem.Items) AppendMenuItem(submenu, child);
        parent.Append(menuItem.Text, menuItem.IsChecked, enabled, submenu, () =>
        {
            if (menuItem.IsEnabled && menuItem.Command?.CanExecute(null) == true) menuItem.Command.Execute(null);
        }, GtkPeers.Report);
    }
}
