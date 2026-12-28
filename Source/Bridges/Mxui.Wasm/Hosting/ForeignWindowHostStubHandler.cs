using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui.Wasm.Hosting;

/// <summary>
/// <see cref="IForeignWindowHost"/> 在 Wasm 桥的<b>降级实现</b>：
/// 浏览器没有 OS 窗口概念 —— "别的进程的窗口"这个操作客体不存在，跨进程嵌挂
/// 与 capture 两条通道都无从谈起（矩阵 ❌，协议/沙箱边界，不是欠账）。
///
/// <para>
/// 本 handler 存在只为两件事：① 类型可构造（MxObject 构造期就需要 handler）；
/// ② <see cref="IForeignWindowHost.IsSupported"/> 如实可查为 <c>false</c> ——
/// 本类<b>刻意不实现</b> <c>IForeignWindowHostPresenter</c>。
/// 布局面照常参与：空 div + SetFrame 落位（与本桥 Panel 的定位机制同一条路）。
/// </para>
/// </summary>
public sealed class ForeignWindowHostStubHandler : ViewHandler<IForeignWindowHost, PlatformView<JSObject>>
{
    public ForeignWindowHostStubHandler() : base(Mapper, CommandMapper) { }

    public static readonly IPropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler> Mapper =
        new PropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewMapper);

    public static readonly ICommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler> CommandMapper =
        new CommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewCommandMapper)
        {
            [LayoutCommands.SetFrame] = MapSetFrame,
        };

    protected override PlatformView<JSObject> CreatePlatformElement()
    {
        var div = DomApiInterop.CreateElement("div");
        // 与本桥 Panel 同款的定位前提：absolute —— 位置完全由父容器的 SetFrame 决定。
        DomApiInterop.SetStyle(div, "position", "absolute");
        return new PlatformView<JSObject>(div, nint.Zero, div.Dispose);
    }

    protected override void ConnectHandler(IForeignWindowHost virtualView, PlatformView<JSObject> platformView)
    {
        // 降级实现没有平台侧装配要做 —— 空实现是刻意的（抽象成员必须落，语义见类注释）。
    }

    protected override void DisconnectHandler(IForeignWindowHost virtualView, PlatformView<JSObject> platformView)
    {
    }

    static void MapSetFrame(ForeignWindowHostStubHandler viewHandler, IForeignWindowHost virtualView, object? args)
    {
        if (args is not Rect rect) return;
        var view = viewHandler.PlatformView?.View;
        if (view is null) return;

        // 与本桥 Panel 同一条路：位置与尺寸都落（rect 是相对父容器的坐标）。
        DomApiInterop.SetStyle(view, "left", $"{rect.X}px");
        DomApiInterop.SetStyle(view, "top", $"{rect.Y}px");
        DomApiInterop.SetStyle(view, "width", $"{rect.Width}px");
        DomApiInterop.SetStyle(view, "height", $"{rect.Height}px");
    }
}
