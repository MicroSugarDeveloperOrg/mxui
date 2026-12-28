using CoreGraphics;
using MicroSugar.Mxui.Hosting;
using UIKit;

namespace MicroSugar.Mxui.iOS.Hosting;

/// <summary>
/// <see cref="IForeignWindowHost"/> 在 iOS 桥的<b>降级实现</b>：
/// 沙箱模型下"别的应用的窗口"这个操作客体不存在 —— 跨进程嵌挂与 capture 两条通道
/// 都无从谈起（矩阵 ❌，沙箱边界，不是欠账）。
///
/// <para>
/// 本 handler 存在只为两件事：① 类型可构造（MxObject 构造期就需要 handler）；
/// ② <see cref="IForeignWindowHost.IsSupported"/> 如实可查为 <c>false</c> ——
/// 本类<b>刻意不实现</b> <c>IForeignWindowHostPresenter</c>。
/// 布局面照常参与：空 UIView + SetFrame 落位（与本桥 Panel 的定位机制同一条路）。
/// </para>
/// </summary>
public sealed class ForeignWindowHostStubHandler : ViewHandler<IForeignWindowHost, PlatformView<UIView>>
{
    public ForeignWindowHostStubHandler() : base(Mapper, CommandMapper) { }

    public static readonly IPropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler> Mapper =
        new PropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewMapper);

    public static readonly ICommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler> CommandMapper =
        new CommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewCommandMapper)
        {
            [LayoutCommands.SetFrame] = MapSetFrame,
        };

    protected override PlatformView<UIView> CreatePlatformElement()
    {
        // 用裸 UIView：本桥的 MxuiUIView 子类嵌在 PanelHandler 内部（手势识别用），
        // 降级占位用不到它。
        var view = new UIView();
        return new PlatformView<UIView>(view, view.Handle.Handle, view.Dispose);
    }

    protected override void ConnectHandler(IForeignWindowHost virtualView, PlatformView<UIView> platformView)
    {
        // 降级实现没有平台侧装配要做 —— 空实现是刻意的（抽象成员必须落，语义见类注释）。
    }

    protected override void DisconnectHandler(IForeignWindowHost virtualView, PlatformView<UIView> platformView)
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
