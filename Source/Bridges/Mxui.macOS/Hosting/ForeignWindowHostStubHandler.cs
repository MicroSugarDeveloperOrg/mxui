using AppKit;
using CoreGraphics;
using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui.macOS.Hosting;

/// <summary>
/// <see cref="IForeignWindowHost"/> 在 macOS 桥的<b>降级实现</b>：
/// NSView/NSWindow 是<b>进程内</b>对象，Window Server 不向第三方暴露 reparent ——
/// 跨进程嵌挂没有公开 API 路径（矩阵 ❌，物理边界）。
/// macOS 上本特性唯一可能的形态是 ScreenCaptureKit 映绘（③，带 TCC 授权墙，待真实需求）。
///
/// <para>
/// 本 handler 存在只为两件事：① 类型可构造（MxObject 构造期就需要 handler）；
/// ② <see cref="IForeignWindowHost.IsSupported"/> 如实可查为 <c>false</c> ——
/// 本类<b>刻意不实现</b> <c>IForeignWindowHostPresenter</c>。
/// 布局面照常参与：空 NSView + SetFrame 落位（与本桥 Panel 的定位机制同一条路）。
/// </para>
/// </summary>
public sealed class ForeignWindowHostStubHandler : ViewHandler<IForeignWindowHost, PlatformView<NSView>>
{
    public ForeignWindowHostStubHandler() : base(Mapper, CommandMapper) { }

    public static readonly IPropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler> Mapper =
        new PropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewMapper);

    public static readonly ICommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler> CommandMapper =
        new CommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewCommandMapper)
        {
            [LayoutCommands.SetFrame] = MapSetFrame,
        };

    protected override PlatformView<NSView> CreatePlatformElement()
    {
        var view = new MxuiContainerView();
        return new PlatformView<NSView>(view, view.Handle, view.Dispose);
    }

    protected override void ConnectHandler(IForeignWindowHost virtualView, PlatformView<NSView> platformView)
    {
        // 降级实现没有平台侧装配要做 —— 空实现是刻意的（抽象成员必须落，语义见类注释）。
    }

    protected override void DisconnectHandler(IForeignWindowHost virtualView, PlatformView<NSView> platformView)
    {
    }

    static void MapSetFrame(ForeignWindowHostStubHandler viewHandler, IForeignWindowHost virtualView, object? args)
    {
        if (args is not Rect rect) return;
        var view = viewHandler.PlatformView?.View;
        if (view is null) return;

        // 与本桥 Panel 同一条路：rect 是相对父容器的坐标，直接落 frame。
        var frame = new CGRect(rect.X, rect.Y, rect.Width, rect.Height);
        if (view.Frame != frame) view.Frame = frame;
    }
}
