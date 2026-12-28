using ITrayIconHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITrayIcon, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.iOS.TrayNotificationPlatform>>;

namespace MicroSugar.Mxui.iOS;

/// <summary>将应用级托盘映射为 iOS 在后台显示的本地通知入口。</summary>
public sealed class TrayIconHandler : ViewHandler<ITrayIcon, PlatformView<TrayNotificationPlatform>>, ITrayIconHandler
{
    public TrayIconHandler() : base(TrayMapper, TrayCommandMapper) { }

    public static readonly IPropertyMapper<ITrayIcon, ITrayIconHandler> TrayMapper =
        new PropertyMapper<ITrayIcon, ITrayIconHandler>(ViewHandler.ViewMapper)
        {
            [nameof(ITrayIcon.Icon)] = MapNotification,
            [nameof(ITrayIcon.ToolTip)] = MapNotification,
            [nameof(ITrayIcon.IsVisible)] = MapNotification,
        };

    public static readonly ICommandMapper<ITrayIcon, ITrayIconHandler> TrayCommandMapper =
        new CommandMapper<ITrayIcon, ITrayIconHandler>(ViewHandler.ViewCommandMapper)
        {
            [TrayCommands.RefreshMenu] = MapNotification,
        };

    protected override PlatformView<TrayNotificationPlatform> CreatePlatformElement()
    {
        var platform = new TrayNotificationPlatform(MxuiApplication.SharedApplication?.Dispatcher);
        return new PlatformView<TrayNotificationPlatform>(platform, 0, platform.Dispose);
    }

    protected override void ConnectHandler(ITrayIcon virtualView, PlatformView<TrayNotificationPlatform> platformView)
        => platformView.View?.Connect(virtualView);

    protected override void DisconnectHandler(ITrayIcon virtualView, PlatformView<TrayNotificationPlatform> platformView)
        => platformView.View?.Dispose();

    private static void MapNotification(ITrayIconHandler handler, ITrayIcon tray)
        => handler?.PlatformView?.View?.Refresh();

    private static void MapNotification(ITrayIconHandler handler, ITrayIcon tray, object? args)
        => MapNotification(handler, tray);
}
