using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui.GTK.Hosting;

/// <summary>
/// <see cref="IForeignWindowHost"/> 在 GTK3 桥的<b>降级实现</b> —— 服务三类会话：
/// Wayland（协议不允许跨进程窗口嵌套）、Windows（GTK3 是 Win32 后端，没有 X 窗口）、
/// macOS（Quartz 后端，同前）。判定在 provider 里走 <see cref="Gtk3X11Support.IsAvailable"/>，
/// 只有 Linux 的 X11 会话才拿到真实现（<see cref="ForeignWindowHostHandler"/>）。
///
/// <para>
/// 本 handler 存在只为两件事：① 类型可构造（MxObject 构造期就需要 handler）；
/// ② <see cref="IForeignWindowHost.IsSupported"/> 如实可查为 <c>false</c> ——
/// 本类<b>刻意不实现</b> <c>IForeignWindowHostPresenter</c>。
/// 布局面照常参与：空 DrawingArea + SetFrame 落位（与本桥 Panel 的定位机制同一条路）。
/// </para>
/// </summary>
public sealed class ForeignWindowHostStubHandler : ViewHandler<IForeignWindowHost, PlatformView<Native.Gtk.DrawingArea>>
{
    public ForeignWindowHostStubHandler() : base(Mapper, CommandMapper) { }

    protected override void ConnectHandler(IForeignWindowHost virtualView, PlatformView<Native.Gtk.DrawingArea> platformView)
    {
        // 降级实现没有平台侧装配要做 —— 空实现是刻意的（抽象成员必须落，语义见类注释）。
    }

    protected override void DisconnectHandler(IForeignWindowHost virtualView, PlatformView<Native.Gtk.DrawingArea> platformView)
    {
    }

    public static readonly IPropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler> Mapper =
        new PropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewMapper);

    public static readonly ICommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler> CommandMapper =
        new CommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewCommandMapper)
        {
            [LayoutCommands.SetFrame] = MapSetFrame,
        };

    protected override PlatformView<Native.Gtk.DrawingArea> CreatePlatformElement()
    {
        Native.GtkThread.Initialize();
        var native = new Native.Gtk.DrawingArea();
        var area = native;
        return new GtkPlatformView<Native.Gtk.DrawingArea>(native);
    }

    static void MapSetFrame(ForeignWindowHostStubHandler viewHandler, IForeignWindowHost virtualView, object? args)
    {
        if (args is not Rect frame) return;
        var area = viewHandler.PlatformView.Peer<DrawingArea>();
        if (area is null) return;

        // 与本桥 Panel 同一条路：位置由父容器（IGtkFrameHost）接纳。
        GtkFrameHosts.From(GtkPeers.Parent(area))?.SetChildFrame(area, frame);
    }
}
