using Microsoft.UI.Xaml.Controls;
using MicroSugar.Mxui.Hosting;
using INativeViewHostHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.Hosting.INativeViewHost, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Controls.Canvas>>;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// <see cref="INativeViewHost"/> 的 WinUI 落地：宿主容器 <see cref="Microsoft.UI.Xaml.Controls.Canvas"/>
///（与 PanelHandler 同款），工厂创建的原生 <see cref="Microsoft.UI.Xaml.FrameworkElement"/>
/// 以 <c>Children.Add</c> + <c>SetLeft/Top(0)</c> + Width/Height 同步填满布局槽。
///
/// <para>
/// <b>生命周期（标准 attach/detach 生命周期）</b>：Connect → Attach（工厂钩子）→ Add；
/// Disconnect → Remove → Detach（销毁钩子）。
/// </para>
///
/// <para>
/// <b>airspace 诚实条款</b>：内嵌区域是原生元素的
/// 合成领地 —— mxui 的 Drawing 内容画不到它上面、对它做 clip/变换一律无效。
/// </para>
///
/// <para>
/// <b>类型不符静默降级</b>：工厂返回的视图不是 <see cref="Microsoft.UI.Xaml.FrameworkElement"/>
///（跨类型注入属编程错误）时，宿主保持空占位 —— 映射链绝不抛。
/// </para>
///
/// <para>
/// <b>⚠️ 本平台未经运行时验证</b>：与 ButtonHandler 同一条注记 —— 只有编译期检查。
/// </para>
/// </summary>
public class NativeViewHostHandler : ViewHandler<INativeViewHost, PlatformView<Microsoft.UI.Xaml.Controls.Canvas>>, INativeViewHostHander
{
    public NativeViewHostHandler()
        : base(NativeViewHostMapper, NativeViewHostCommandMapper)
    {
    }

    public static IPropertyMapper<INativeViewHost, INativeViewHostHander> NativeViewHostMapper = new PropertyMapper<INativeViewHost, INativeViewHostHander>(ViewHandler.ViewMapper)
    {
    };

    public static ICommandMapper<INativeViewHost, INativeViewHostHander> NativeViewHostCommandMapper = new CommandMapper<INativeViewHost, INativeViewHostHander>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<Microsoft.UI.Xaml.Controls.Canvas> CreatePlatformElement()
    {
        var canvas = new Microsoft.UI.Xaml.Controls.Canvas();
        // handle 传 Zero（TextBlockHandler 同例）：句柄扩展在本桥不可用，布局不依赖它。
        return new PlatformView<Microsoft.UI.Xaml.Controls.Canvas>(canvas, nint.Zero, default!);
    }

    protected override void ConnectHandler(INativeViewHost virtualView, PlatformView<Microsoft.UI.Xaml.Controls.Canvas> platformView)
    {
        if (platformView.View is not { } canvas) return;

        // Attach：跑子类工厂钩子创建原生元素，挂进容器。
        if (virtualView.AttachNativeControl() is not Microsoft.UI.Xaml.FrameworkElement element) return;

        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(element, 0d);
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(element, 0d);
        canvas.Children.Add(element);
        _element = element;
    }

    protected override void DisconnectHandler(INativeViewHost virtualView, PlatformView<Microsoft.UI.Xaml.Controls.Canvas> platformView)
    {
        if (platformView.View is not { } canvas) return;

        if (_element is { } element)
        {
            canvas.Children.Remove(element);
            _element = null;
        }

        // Detach：跑子类销毁钩子（标准 detach 生命周期）。
        virtualView.DetachNativeControl();
    }

    Microsoft.UI.Xaml.FrameworkElement? _element;

    static void MapSetFrame(INativeViewHostHander viewHandler, INativeViewHost virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var canvas = viewHandler.PlatformView?.View as Microsoft.UI.Xaml.Controls.Canvas;
        if (canvas is null) return;

        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(canvas, rect.X);
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(canvas, rect.Y);
        if (SizeDiffers(canvas.Width, rect.Width)) canvas.Width = rect.Width;
        if (SizeDiffers(canvas.Height, rect.Height)) canvas.Height = rect.Height;

        // 内嵌元素从容器 (0,0) 起填满槽位。
        if (((NativeViewHostHandler)viewHandler)._element is not { } element) return;
        if (SizeDiffers(element.Width, rect.Width)) element.Width = rect.Width;
        if (SizeDiffers(element.Height, rect.Height)) element.Height = rect.Height;
    }

    // WinUI 的 Width/Height 初值是 NaN（TextBlockHandler.SizeDiffers 同一条注释）。
    static bool SizeDiffers(double current, double target) =>
        double.IsNaN(current) || Math.Abs(current - target) > 1e-6;
}
