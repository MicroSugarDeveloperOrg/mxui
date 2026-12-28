using Android.Widget;
using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui.Android.Hosting;

/// <summary>
/// <see cref="IForeignWindowHost"/> 在 Android 桥的<b>降级实现</b>：
/// 沙箱模型下"别的应用的窗口"这个操作客体不存在（Activity 归系统调度，跨应用嵌入
/// 没有 API），跨进程嵌挂与 capture 两条通道都无从谈起（矩阵 ❌，沙箱边界，不是欠账）。
///
/// <para>
/// 本 handler 存在只为两件事：① 类型可构造（MxObject 构造期就需要 handler）；
/// ② <see cref="IForeignWindowHost.IsSupported"/> 如实可查为 <c>false</c> ——
/// 本类<b>刻意不实现</b> <c>IForeignWindowHostPresenter</c>。
/// 布局面照常参与：空 FrameLayout + 共享 SetFrame 命令落位（与本桥 Panel 同一条路 ——
/// SetFrame 在 <c>MxuiPlatformCommands.Default</c> 上，链式继承即可）。
/// </para>
/// </summary>
public sealed class ForeignWindowHostStubHandler : ViewHandler<IForeignWindowHost, PlatformView<FrameLayout>>
{
    public ForeignWindowHostStubHandler() : base(Mapper, CommandMapper) { }

    public static readonly IPropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler> Mapper =
        new PropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewMapper);

    public static readonly ICommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler> CommandMapper =
        new CommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(MxuiPlatformCommands.Default);

    protected override PlatformView<FrameLayout> CreatePlatformElement()
    {
        var context = AndroidContext.CurrentActivity
            ?? throw new InvalidOperationException(
                "AndroidContext.CurrentActivity is null. " +
                "Ensure MainActivity.OnCreate sets it before constructing views.");

        var view = new FrameLayout(context);   // 裸 FrameLayout：MxuiFrameLayout 嵌在 PanelHandler 内部，降级占位用不到
        return new PlatformView<FrameLayout>(view, nint.Zero, view.Dispose);
    }

    protected override void ConnectHandler(IForeignWindowHost virtualView, PlatformView<FrameLayout> platformView)
    {
        // 降级实现没有平台侧装配要做 —— 空实现是刻意的（抽象成员必须落，语义见类注释）。
    }

    protected override void DisconnectHandler(IForeignWindowHost virtualView, PlatformView<FrameLayout> platformView)
    {
    }
}
