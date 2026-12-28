using MicroSugar.Mxui.StatusNotifier;
using ITrayIconHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITrayIcon, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.StatusNotifier.StatusNotifierPlatform>>;

namespace MicroSugar.Mxui.GTK4;

/// <summary>GTK4 的 Linux 托盘适配，使用共享的 StatusNotifierItem D-Bus 后端。</summary>
public sealed class TrayIconHandler : ViewHandler<ITrayIcon, PlatformView<StatusNotifierPlatform>>, ITrayIconHandler
{
    public TrayIconHandler() : base(TrayMapper, TrayCommandMapper) { }

    public static readonly IPropertyMapper<ITrayIcon, ITrayIconHandler> TrayMapper =
        new PropertyMapper<ITrayIcon, ITrayIconHandler>(ViewHandler.ViewMapper)
        {
            [nameof(ITrayIcon.Icon)] = MapProperties,
            [nameof(ITrayIcon.ToolTip)] = MapProperties,
            [nameof(ITrayIcon.IsVisible)] = MapProperties,
        };

    public static readonly ICommandMapper<ITrayIcon, ITrayIconHandler> TrayCommandMapper =
        new CommandMapper<ITrayIcon, ITrayIconHandler>(ViewHandler.ViewCommandMapper)
        {
            [TrayCommands.RefreshMenu] = MapRefreshMenu,
        };

    protected override PlatformView<StatusNotifierPlatform> CreatePlatformElement()
    {
        var platform = new StatusNotifierPlatform();
        return new PlatformView<StatusNotifierPlatform>(platform, 0, platform.Dispose);
    }

    protected override void ConnectHandler(ITrayIcon virtualView, PlatformView<StatusNotifierPlatform> platformView)
        => platformView.View?.Connect(virtualView);

    protected override void DisconnectHandler(ITrayIcon virtualView, PlatformView<StatusNotifierPlatform> platformView)
        => platformView.View?.Dispose();

    private static StatusNotifierHost? GetHost(ITrayIconHandler? handler)
        => handler?.PlatformView?.View?.Host;

    private static void MapProperties(ITrayIconHandler handler, ITrayIcon tray)
        => GetHost(handler)?.RefreshProperties();

    private static void MapRefreshMenu(ITrayIconHandler handler, ITrayIcon tray, object? args)
        => GetHost(handler)?.RefreshMenu();
}
