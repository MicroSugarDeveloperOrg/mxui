using System.Windows.Forms;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<System.Windows.Forms.Form>>;

namespace MicroSugar.Mxui.WinForms;

// Standard NativeMenu on WinForms: a native MenuStrip docked at the top of the client area. The window content moves
// into a fill panel under the strip (or, with the custom title bar, the strip docks at the top of the title wrapper's
// body), and the strip height is excluded from the client size reported to Core.
public partial class WindowHandler
{
    private MenuStrip? _menuStrip;
    private Panel? _menuBody;

    static void MapNativeMenu(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyNativeMenu(v.NativeMenu);
    }

    static void MapRefreshNativeMenu(IWindowHandler h, IWindow v, object? args)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyNativeMenu(v.NativeMenu);
    }

    /// <summary>Device-pixel height taken by the menu bar (0 without a menu).</summary>
    int MenuBandDevice() => _menuStrip is { IsDisposed: false, Parent: not null } strip ? strip.Height : 0; // Visible is false until the form shows

    void ApplyNativeMenu(INativeMenu? menu)
    {
        if (PlatformView?.View is not Form form) return;
        if (menu is null || menu.Items.Count == 0) { RemoveNativeMenu(form); return; }
        if (_menuStrip is null)
        {
            _menuStrip = new MenuStrip { Dock = DockStyle.Top };
            if (_titleBarBodyHost is { } titleBody)
            {
                titleBody.Controls.Add(_menuStrip);
            }
            else
            {
                _menuBody = new Panel { Dock = DockStyle.Fill };
                var content = form.Controls.Cast<Control>().ToList();
                form.SuspendLayout();
                foreach (var control in content) { form.Controls.Remove(control); _menuBody.Controls.Add(control); }
                // Docking runs from the end of the collection: the strip (added last) docks first.
                form.Controls.Add(_menuBody);
                form.Controls.Add(_menuStrip);
                form.ResumeLayout(true);
            }
            form.MainMenuStrip = _menuStrip;
        }
        _menuStrip.SuspendLayout();
        _menuStrip.Items.Clear();
        foreach (var item in menu.Items) _menuStrip.Items.Add(CreateMenuItem(item));
        _menuStrip.ResumeLayout(true);
        Form_ClientSizeChanged(form, EventArgs.Empty);
    }

    void RemoveNativeMenu(Form form)
    {
        if (_menuStrip is null) return;
        form.SuspendLayout();
        _menuStrip.Parent?.Controls.Remove(_menuStrip);
        if (_menuBody is { } body)
        {
            var content = body.Controls.Cast<Control>().ToList();
            form.Controls.Remove(body);
            foreach (var control in content) { body.Controls.Remove(control); form.Controls.Add(control); }
            body.Dispose();
        }
        form.MainMenuStrip = null;
        _menuStrip.Dispose();
        _menuStrip = null; _menuBody = null;
        form.ResumeLayout(true);
        Form_ClientSizeChanged(form, EventArgs.Empty);
    }

    private static ToolStripItem CreateMenuItem(ITrayMenuItemBase item)
    {
        if (item is ITrayMenuSeparator) return new ToolStripSeparator();
        if (item is not ITrayMenuItem menuItem) throw new NotSupportedException($"Unsupported menu item: {item.GetType().FullName}.");
        var native = new ToolStripMenuItem(menuItem.Text)
        {
            Checked = menuItem.IsChecked,
            Enabled = menuItem.IsEnabled && (menuItem.Command?.CanExecute(null) ?? true),
        };
        foreach (var child in menuItem.Items) native.DropDownItems.Add(CreateMenuItem(child));
        if (menuItem.Items.Count == 0)
            native.Click += (_, _) => { if (menuItem.IsEnabled && menuItem.Command?.CanExecute(null) == true) menuItem.Command.Execute(null); };
        return native;
    }
}
