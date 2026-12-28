using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui.GTK4.Hosting;

/// <summary>
/// <see cref="IForeignWindowHost"/> 在 GTK4 桥的<b>降级实现</b>：
/// GTK4 删除了 Gtk.Plug/Socket（为 Wayland 让路），widget 层没有可接纳外部 X 窗口的容器 ——
/// 跨进程嵌挂在本桥<b>物理上不可行</b>。
///
/// <para>
/// 本 handler 存在只为两件事：① 类型可构造（MxObject 构造期就需要 handler，
/// 否则是异常黑洞而不是可查的能力位）；② <see cref="IForeignWindowHost.IsSupported"/>
/// 如实可查为 <c>false</c> —— 本类<b>刻意不实现</b> <c>IForeignWindowHostPresenter</c>。
/// 布局面照常参与：空容器 + SetFrame 落位，应用摆它不崩，只是一块空占位。
/// </para>
/// </summary>
public sealed class ForeignWindowHostStubHandler : ViewHandler<IForeignWindowHost, PlatformView<Gtk.Box>>
{
    public ForeignWindowHostStubHandler() : base(Mapper, CommandMapper) { }

    public static readonly IPropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler> Mapper =
        new PropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewMapper);

    public static readonly ICommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler> CommandMapper =
        new CommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewCommandMapper)
        {
            [LayoutCommands.SetFrame] = MapSetFrame,
        };

    protected override PlatformView<Gtk.Box> CreatePlatformElement()
    {
        // 与本桥 Panel 同一款空容器：位置由父容器的 SetChildFrame 接纳（GTK 的 widget
        // 不能把位置写在自己身上）。
        var widget = new Layout().Widget;
        return new PlatformView<Gtk.Box>(widget, widget.Handle.DangerousGetHandle(), widget.Dispose);
    }

    protected override void ConnectHandler(IForeignWindowHost virtualView, PlatformView<Gtk.Box> platformView)
    {
        // 降级实现没有平台侧装配要做 —— 空实现是刻意的（抽象成员必须落，语义见类注释）。
    }

    protected override void DisconnectHandler(IForeignWindowHost virtualView, PlatformView<Gtk.Box> platformView)
    {
    }

    static void MapSetFrame(ForeignWindowHostStubHandler viewHandler, IForeignWindowHost virtualView, object? args)
    {
        if (args is not Rect frame) return;
        var widget = viewHandler.PlatformView?.View;
        if (widget is null) return;

        GtkFrameHosts.From(widget.GetParent())?.SetChildFrame(widget, frame);
    }
}
