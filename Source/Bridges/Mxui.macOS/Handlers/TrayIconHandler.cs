using AppKit;
using Foundation;
using ITrayIconHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITrayIcon, MicroSugar.Mxui.PlatformView<AppKit.NSStatusItem>>;

namespace MicroSugar.Mxui.macOS;

/// <summary>将应用级 <see cref="ITrayIcon"/> 呈现为 macOS 菜单栏状态项。</summary>
public sealed class TrayIconHandler : ViewHandler<ITrayIcon, PlatformView<NSStatusItem>>, ITrayIconHandler
{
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

    protected override PlatformView<NSStatusItem> CreatePlatformElement()
    {
        var statusBar = NSStatusBar.SystemStatusBar;
        var item = statusBar.CreateStatusItem(NSStatusItemLength.Square);
        item.Button.ImageScaling = NSImageScale.ProportionallyDown;
        return new PlatformView<NSStatusItem>(item, item.Handle, () => statusBar.RemoveStatusItem(item));
    }

    protected override void ConnectHandler(ITrayIcon virtualView, PlatformView<NSStatusItem> platformView)
    {
        if (platformView.View is { } item)
            RebuildMenu(item, virtualView);
    }

    protected override void DisconnectHandler(ITrayIcon virtualView, PlatformView<NSStatusItem> platformView)
    {
        var menu = platformView.View?.Menu;
        if (platformView.View is { } item)
            item.Menu = null;
        menu?.Dispose();
    }

    private static NSStatusItem? GetStatusItem(ITrayIconHandler? handler) => handler?.PlatformView?.View;

    private static void MapIcon(ITrayIconHandler handler, ITrayIcon tray)
    {
        var item = GetStatusItem(handler);
        if (item is null) return;

        item.Button.Image = TryCreateImage(tray.Icon);
        MapVisible(handler, tray);
    }

    private static void MapToolTip(ITrayIconHandler handler, ITrayIcon tray)
    {
        var item = GetStatusItem(handler);
        if (item?.Button is { } button)
            button.ToolTip = tray.ToolTip ?? string.Empty;
    }

    private static void MapVisible(ITrayIconHandler handler, ITrayIcon tray)
    {
        var item = GetStatusItem(handler);
        if (item is not null && item.Visible != tray.IsVisible)
            item.Visible = tray.IsVisible;
    }

    private static void MapRefreshMenu(ITrayIconHandler handler, ITrayIcon tray, object? args)
    {
        if (GetStatusItem(handler) is { } item)
            RebuildMenu(item, tray);
    }

    private static void RebuildMenu(NSStatusItem statusItem, ITrayIcon tray)
    {
        var oldMenu = statusItem.Menu;
        var menu = new NSMenu { AutoEnablesItems = false };
        foreach (var item in tray.Menu.Items)
            menu.AddItem(CreateNativeItem(item));
        statusItem.Menu = menu;
        oldMenu?.Dispose();
    }

    private static NSMenuItem CreateNativeItem(ITrayMenuItemBase item)
    {
        if (item is ITrayMenuSeparator)
            return NSMenuItem.SeparatorItem;
        if (item is not ITrayMenuItem menuItem)
            throw new NotSupportedException($"Unsupported tray menu item: {item.GetType().FullName}.");

        var native = new NSMenuItem(menuItem.Text, (_, _) => Execute(menuItem))
        {
            Enabled = menuItem.IsEnabled && (menuItem.Command?.CanExecute(null) ?? true),
            State = menuItem.IsChecked ? NSCellStateValue.On : NSCellStateValue.Off,
        };
        if (menuItem.Items.Count > 0)
        {
            var childMenu = new NSMenu { AutoEnablesItems = false };
            foreach (var child in menuItem.Items)
                childMenu.AddItem(CreateNativeItem(child));
            native.Submenu = childMenu;
        }
        return native;
    }

    private static void Execute(ITrayMenuItem item)
    {
        if (item.IsEnabled && item.Command?.CanExecute(null) == true)
            item.Command.Execute(null);
    }

    /// <summary>
    /// 图标 → <see cref="NSImage"/>。
    ///
    /// <para>
    /// <b>这里刻意只是一行转发</b>：解码本身放在
    /// <see cref="ImageDecoder"/>，理由是"怎么解"在本桥有三个调用点
    /// （此处、<c>WindowHandler.MapIcon</c>、<c>ImageLayers.TryDecode</c>），
    /// 各写一份正是这次崩溃的来源 —— 三份里只有这一份的 catch 接不住
    /// <see cref="System.Exception"/>，于是"图标路径写错"变成了"应用起不来"。
    /// 那份类型注释里有完整的来龙去脉。
    /// </para>
    ///
    /// <para>
    /// <b>这个调用点为什么对"不抛"特别敏感</b>：它在 <c>Icon</c> 的属性映射链上
    /// （<c>SetValue</c> → <c>OnBindablePropertyValueChanged</c> → <c>UpdateValue</c> →
    /// <c>UpdateProperty</c>），整条链<b>没有 try</b>，而它又是在 <c>OnCreatingTray()</c>
    /// 里被同步触发的 —— 也就是说异常会直接掀掉<b>应用启动</b>，连窗口都见不到。
    /// </para>
    /// </summary>
    private static NSImage? TryCreateImage(ImageSource? source) => ImageDecoder.TryDecode(source);
}
