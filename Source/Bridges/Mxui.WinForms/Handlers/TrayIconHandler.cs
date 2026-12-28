using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ITrayIconHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITrayIcon, MicroSugar.Mxui.PlatformView<System.Windows.Forms.NotifyIcon>>;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// WinForms 系统托盘适配。TrayIcon 虽然不是布局视图，仍复用 ViewHandler 的
/// PropertyMapper / CommandMapper 生命周期，因此属性和菜单变更与其它 mxui 对象一致。
/// </summary>
public sealed class TrayIconHandler : ViewHandler<ITrayIcon, PlatformView<NotifyIcon>>, ITrayIconHandler
{
    private MouseEventHandler? _mouseClick;

    public TrayIconHandler() : base(TrayMapper, TrayCommandMapper) { }

    public static readonly IPropertyMapper<ITrayIcon, ITrayIconHandler> TrayMapper =
        new PropertyMapper<ITrayIcon, ITrayIconHandler>(ViewHandler.ViewMapper)
        {
            [nameof(ITrayIcon.Icon)] = MapIcon,
            [nameof(ITrayIcon.ToolTip)] = MapToolTip,
            [nameof(ITrayIcon.IsVisible)] = MapVisible,
        };

    public static readonly ICommandMapper<ITrayIcon, ITrayIconHandler> TrayCommandMapper =
        new CommandMapper<ITrayIcon, ITrayIconHandler>(ViewHandler.ViewCommandMapper)
        {
            [TrayCommands.RefreshMenu] = MapRefreshMenu,
        };

    protected override PlatformView<NotifyIcon> CreatePlatformElement()
    {
        var icon = new NotifyIcon();
        return new PlatformView<NotifyIcon>(icon, 0, () =>
        {
            icon.Visible = false;
            icon.ContextMenuStrip?.Dispose();
            icon.Icon?.Dispose();
            icon.Dispose();
        });
    }

    protected override void ConnectHandler(ITrayIcon virtualView, PlatformView<NotifyIcon> platformView)
    {
        if (platformView.View is not { } icon) return;
        _mouseClick = (_, args) =>
        {
            if (args.Button == MouseButtons.Left)
                virtualView.OnActivated(EventArgs.Empty);
        };
        icon.MouseClick += _mouseClick;
        RebuildMenu(icon, virtualView);
    }

    protected override void DisconnectHandler(ITrayIcon virtualView, PlatformView<NotifyIcon> platformView)
    {
        if (platformView.View is not { } icon) return;
        if (_mouseClick is not null) icon.MouseClick -= _mouseClick;
        _mouseClick = null;
    }

    private static NotifyIcon? GetIcon(ITrayIconHandler? handler) => handler?.PlatformView?.View;

    private static void MapIcon(ITrayIconHandler handler, ITrayIcon tray)
    {
        var native = GetIcon(handler);
        if (native is null) return;

        Icon? replacement = TryCreateIcon(tray.Icon);
        if (tray.Icon is not null && replacement is null) return;

        var previous = native.Icon;
        native.Icon = replacement;
        previous?.Dispose();
        MapVisible(handler, tray);
    }

    private static void MapToolTip(ITrayIconHandler handler, ITrayIcon tray)
    {
        var native = GetIcon(handler);
        if (native is null) return;

        // Shell_NotifyIcon 的提示文字上限是 63 个字符。截断而不抛异常，
        // 使跨平台模型不被 Windows 的单个平台限制绑死。
        var text = tray.ToolTip ?? string.Empty;
        if (text.Length > 63) text = text.Substring(0, 63);
        if (native.Text != text) native.Text = text;
    }

    private static void MapVisible(ITrayIconHandler handler, ITrayIcon tray)
    {
        var native = GetIcon(handler);
        if (native is null) return;

        // NotifyIcon 要求先设置 Icon 才允许 Visible=true。模型保留用户的可见性意图，
        // 图标随后赋值时 MapIcon 会再次调用本方法并把它真正呈现出来。
        var visible = tray.IsVisible && native.Icon is not null;
        if (native.Visible != visible) native.Visible = visible;
    }

    private static void MapRefreshMenu(ITrayIconHandler handler, ITrayIcon tray, object? args)
    {
        if (GetIcon(handler) is { } native) RebuildMenu(native, tray);
    }

    private static void RebuildMenu(NotifyIcon native, ITrayIcon tray)
    {
        var oldMenu = native.ContextMenuStrip;
        var menu = new ContextMenuStrip();
        foreach (var item in tray.Menu.Items)
            menu.Items.Add(CreateNativeItem(item));
        native.ContextMenuStrip = menu;
        oldMenu?.Dispose();
    }

    private static ToolStripItem CreateNativeItem(ITrayMenuItemBase item)
    {
        if (item is ITrayMenuSeparator) return new ToolStripSeparator();
        if (item is not ITrayMenuItem menuItem)
            throw new NotSupportedException($"Unsupported tray menu item: {item.GetType().FullName}.");

        var native = new ToolStripMenuItem(menuItem.Text)
        {
            Checked = menuItem.IsChecked,
            Enabled = menuItem.IsEnabled && (menuItem.Command?.CanExecute(null) ?? true),
        };
        foreach (var child in menuItem.Items)
            native.DropDownItems.Add(CreateNativeItem(child));
        native.Click += (_, _) =>
        {
            if (menuItem.IsEnabled && menuItem.Command?.CanExecute(null) == true)
                menuItem.Command.Execute(null);
        };
        return native;
    }

    private static Icon? TryCreateIcon(ImageSource? source)
    {
        if (source is null) return null;
        try
        {
            if (source.ToLocalFilePath() is { } path)
            {
                if (string.Equals(Path.GetExtension(path), ".ico", StringComparison.OrdinalIgnoreCase))
                    return new Icon(path);
                using var image = Image.FromFile(path);
                return CreateIcon(image);
            }
            if (source.Bytes is { } bytes)
            {
                using var stream = new MemoryStream(bytes);
                if (IsIcon(bytes))
                {
                    using var icon = new Icon(stream);
                    return (Icon)icon.Clone();
                }
                using var image = Image.FromStream(stream);
                return CreateIcon(image);
            }
            if (source.Stream is { } input)
            {
                using var image = Image.FromStream(input);
                return CreateIcon(image);
            }
        }
        catch (ArgumentException) { }
        catch (IOException) { }
        return null;
    }

    private static bool IsIcon(byte[] bytes)
        => bytes.Length >= 4 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 1 && bytes[3] == 0;

    private static Icon CreateIcon(Image image)
    {
        // Icon.FromHandle 不拥有 HICON；先 Clone，再显式释放原始句柄，避免每次换图标泄漏 GDI 资源。
        using var bitmap = new Bitmap(image);
        var nativeHandle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(nativeHandle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(nativeHandle);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);
}
