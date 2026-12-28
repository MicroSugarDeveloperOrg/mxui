using Gtk;
using GtkWindow = Gtk.Window;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<Gtk.Window>>;

namespace MicroSugar.Mxui.GTK4;

// Standard NativeMenu on GTK4: a native PopoverMenuBar built from a GMenu model. Items activate actions in a
// window-scoped "mxmenu" action group; separators become GMenu sections. A vertical box (menu bar, then the content
// host) becomes the content root wherever the host used to sit (window child or title overlay child). The client size
// still comes from the host's own allocation, so the menu bar is excluded automatically.
public partial class WindowHandler
{
    private const string MenuActionGroup = "mxmenu";
    private Box? _menuBox;
    private PopoverMenuBar? _menuBar;

    /// <summary>The widget that sits where the content goes: the menu box when a native menu is shown, else the host.</summary>
    Widget ContentRoot(Layout host) => _menuBox is { } box ? box : host.Widget;

    static void MapNativeMenu(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyNativeMenu(v.NativeMenu);
    }

    static void MapRefreshNativeMenu(IWindowHandler h, IWindow v, object? args)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyNativeMenu(v.NativeMenu);
    }

    void ApplyNativeMenu(INativeMenu? menu)
    {
        if (PlatformView?.View is not GtkWindow window) return;
        if (menu is null || menu.Items.Count == 0) { RemoveNativeMenu(window); return; }
        var host = _contentHost ??= new Layout();
        var actions = Gio.SimpleActionGroup.New();
        var counter = 0;
        var model = BuildMenuModel(menu.Items, actions, ref counter);
        window.InsertActionGroup(MenuActionGroup, actions);
        if (_menuBox is null)
        {
            var root = host.Widget;
            var parentIsWindow = ReferenceEquals(window.Child, root);
            var overlay = _titleOverlay;
            if (parentIsWindow) window.SetChild(null);
            else if (overlay is not null && ReferenceEquals(overlay.Child, root)) overlay.SetChild(null);
            var box = Box.New(Gtk.Orientation.Vertical, 0);
            box.SetHexpand(true); box.SetVexpand(true);
            box.MarginTop = root.MarginTop; root.MarginTop = 0;
            _menuBar = PopoverMenuBar.NewFromModel(model);
            box.Append(_menuBar);
            box.Append(root);
            _menuBox = box;
            if (overlay is not null) overlay.SetChild(box); else window.SetChild(box);
        }
        else _menuBar!.SetMenuModel(model);
    }

    void RemoveNativeMenu(GtkWindow window)
    {
        if (_menuBox is not { } box) return;
        window.InsertActionGroup(MenuActionGroup, null);
        var host = _contentHost;
        var overlay = _titleOverlay;
        if (overlay is not null && ReferenceEquals(overlay.Child, box)) overlay.SetChild(null);
        else if (ReferenceEquals(window.Child, box)) window.SetChild(null);
        if (host is not null)
        {
            box.Remove(host.Widget);
            host.Widget.MarginTop = box.MarginTop;
            if (overlay is not null) overlay.SetChild(host.Widget); else window.SetChild(host.Widget);
        }
        _menuBox = null; _menuBar = null;
    }

    private static Gio.Menu BuildMenuModel(IEnumerable<ITrayMenuItemBase> items, Gio.SimpleActionGroup actions, ref int counter)
    {
        // GMenu has no separator item: entries between separators form sections.
        var sections = new List<Gio.Menu>();
        var current = Gio.Menu.New();
        var currentHasItems = false;
        foreach (var item in items)
        {
            if (item is ITrayMenuSeparator)
            {
                if (currentHasItems) { sections.Add(current); current = Gio.Menu.New(); currentHasItems = false; }
                continue;
            }
            if (item is not ITrayMenuItem menuItem) throw new NotSupportedException($"Unsupported menu item: {item.GetType().FullName}.");
            if (menuItem.Items.Count > 0)
            {
                current.AppendSubmenu(menuItem.Text, BuildMenuModel(menuItem.Items, actions, ref counter));
            }
            else
            {
                var name = "item" + counter++;
                var action = menuItem.IsChecked
                    ? Gio.SimpleAction.NewStateful(name, null, GLib.Variant.NewBoolean(true))
                    : Gio.SimpleAction.New(name, null);
                action.SetEnabled(menuItem.IsEnabled && (menuItem.Command?.CanExecute(null) ?? true));
                action.OnActivate += (_, _) => { if (menuItem.IsEnabled && menuItem.Command?.CanExecute(null) == true) menuItem.Command.Execute(null); };
                actions.AddAction(action);
                current.Append(menuItem.Text, MenuActionGroup + "." + name);
            }
            currentHasItems = true;
        }
        if (sections.Count == 0) return current;
        if (currentHasItems) sections.Add(current);
        var outer = Gio.Menu.New();
        foreach (var section in sections) outer.AppendSection(null, section);
        return outer;
    }
}
