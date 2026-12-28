using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui.WinUI.Hosting;

/// <summary>
/// <see cref="IForeignWindowHost"/> 在 WinUI 桥的<b>降级实现</b>（本特性首发不含 WinUI）：
/// WinUI 3 的顶层窗口虽是 HWND、技术上可行（矩阵 ⚠️ 档），但 XAML 内容与外来 HWND
/// 的 airspace 处理（XAML Islands 的整层覆盖语义）尚未在 spike 里验证，不在本次范围内。
///
/// <para>
/// 本 handler 存在只为两件事：① 类型可构造（MxObject 构造期就需要 handler）；
/// ② <see cref="IForeignWindowHost.IsSupported"/> 如实可查为 <c>false</c> ——
/// 本类<b>刻意不实现</b> <c>IForeignWindowHostPresenter</c>。真实现立项时，
/// 由实现 presenter 的正式 handler 替换本类，控件层零改动。
/// 布局面照常参与：空 Canvas + SetFrame 落位（与本桥 Panel 的定位机制同一条路）。
/// </para>
/// </summary>
public sealed class ForeignWindowHostStubHandler : ViewHandler<IForeignWindowHost, PlatformView<Microsoft.UI.Xaml.Controls.Canvas>>
{
    public ForeignWindowHostStubHandler() : base(Mapper, CommandMapper) { }

    public static readonly IPropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler> Mapper =
        new PropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewMapper);

    public static readonly ICommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler> CommandMapper =
        new CommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewCommandMapper)
        {
            [LayoutCommands.SetFrame] = MapSetFrame,
        };

    protected override PlatformView<Microsoft.UI.Xaml.Controls.Canvas> CreatePlatformElement()
    {
        // 用裸 Canvas：本桥的 MxuiCanvas 子类嵌在 PanelHandler 内部、只为光标服务，
        // 降级占位用不到它。
        var canvas = new Microsoft.UI.Xaml.Controls.Canvas();
        return new PlatformView<Microsoft.UI.Xaml.Controls.Canvas>(canvas, nint.Zero, default!);
    }

    protected override void ConnectHandler(IForeignWindowHost virtualView, PlatformView<Microsoft.UI.Xaml.Controls.Canvas> platformView)
    {
        // 降级实现没有平台侧装配要做 —— 空实现是刻意的（抽象成员必须落，语义见类注释）。
    }

    protected override void DisconnectHandler(IForeignWindowHost virtualView, PlatformView<Microsoft.UI.Xaml.Controls.Canvas> platformView)
    {
    }

    static void MapSetFrame(ForeignWindowHostStubHandler viewHandler, IForeignWindowHost virtualView, object? args)
    {
        if (args is not Rect rect) return;
        var canvas = viewHandler.PlatformView?.View;
        if (canvas is null) return;

        // 与本桥 Panel 同一条路：位置与尺寸都落（rect 是相对父容器的坐标）。
        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(canvas, rect.X);
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(canvas, rect.Y);
        if (SizeDiffers(canvas.Width, rect.Width)) canvas.Width = rect.Width;
        if (SizeDiffers(canvas.Height, rect.Height)) canvas.Height = rect.Height;
    }

    static bool SizeDiffers(double current, double incoming)
        => Math.Abs(current - incoming) >= 0.5d;
}
