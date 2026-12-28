using ITrayIconHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITrayIcon, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.WinUI.WinUITrayIcon>>;

namespace MicroSugar.Mxui.WinUI;

/// <summary>Maps an application tray icon to the Windows notification area.</summary>
public sealed class TrayIconHandler : ViewHandler<ITrayIcon, PlatformView<WinUITrayIcon>>, ITrayIconHandler
{
    public TrayIconHandler() : base(TrayMapper, TrayCommandMapper) { }

    public static readonly IPropertyMapper<ITrayIcon, ITrayIconHandler> TrayMapper =
        new PropertyMapper<ITrayIcon, ITrayIconHandler>(ViewHandler.ViewMapper)
        {
            [nameof(ITrayIcon.Icon)] = (handler, tray) => handler.PlatformView?.View?.SetIcon(tray.Icon),
            [nameof(ITrayIcon.ToolTip)] = (handler, tray) => handler.PlatformView?.View?.Update(),
            [nameof(ITrayIcon.IsVisible)] = (handler, tray) => handler.PlatformView?.View?.Update(),
        };

    public static readonly ICommandMapper<ITrayIcon, ITrayIconHandler> TrayCommandMapper =
        new CommandMapper<ITrayIcon, ITrayIconHandler>(ViewHandler.ViewCommandMapper)
        {
            [TrayCommands.RefreshMenu] = (handler, _, _) => handler.PlatformView?.View?.RefreshMenu(),
        };

    protected override PlatformView<WinUITrayIcon> CreatePlatformElement()
    {
        var icon = new WinUITrayIcon();
        return new(icon, icon.Handle, icon.Dispose);
    }

    protected override void ConnectHandler(ITrayIcon virtualView, PlatformView<WinUITrayIcon> platformView)
    {
        if (platformView.View is { } icon) icon.View = virtualView;
    }

    protected override void DisconnectHandler(ITrayIcon virtualView, PlatformView<WinUITrayIcon> platformView)
    {
        if (platformView.View is not { } icon) return;
        icon.View = null;
        icon.SetIcon(null);
    }
}
