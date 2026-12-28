using CoreGraphics;
using MicroSugar.Mxui.Hosting;
using INativeViewHostHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.Hosting.INativeViewHost, MicroSugar.Mxui.PlatformView<UIKit.UIView>>;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// <see cref="INativeViewHost"/> 的 iOS 落地：宿主容器 <see cref="UIKit.UIView"/>
///（与 PanelHandler 同款），工厂创建的原生 <c>UIView</c> 经 <c>AddSubview</c> 挂进来，
/// <c>Frame</c> 随布局槽同步（SetFrame 时把子视图拉到容器 bounds）。
///
/// <para>
/// <b>生命周期（标准 attach/detach 生命周期）</b>：Connect → Attach（工厂钩子）→ AddSubview；
/// Disconnect → RemoveFromSuperview → Detach（销毁钩子）。
/// </para>
///
/// <para>
/// <b>airspace 诚实条款</b>：内嵌区域是原生视图的
/// 绘制领地 —— mxui 的 Drawing 内容画不到它上面、对它做 clip/变换一律无效。
/// </para>
///
/// <para>
/// <b>类型不符静默降级</b>：工厂返回的视图不是 <c>UIView</c>
///（跨类型注入属编程错误）时，宿主保持空占位 —— 映射链绝不抛。
/// </para>
///
/// <para>
/// <b>⚠️ 本平台未经真机验证</b>：与 TextBlockHandler 同一条注记 —— 只有编译期检查。
/// </para>
/// </summary>
public class NativeViewHostHandler : ViewHandler<INativeViewHost, PlatformView<UIKit.UIView>>, INativeViewHostHander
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

    protected override PlatformView<UIKit.UIView> CreatePlatformElement()
    {
        var container = new UIKit.UIView();
        return new PlatformView<UIKit.UIView>(container, container.Handle.Handle, container.Dispose);
    }

    protected override void ConnectHandler(INativeViewHost virtualView, PlatformView<UIKit.UIView> platformView)
    {
        if (platformView.View is not { } container) return;

        // Attach：跑子类工厂钩子创建原生视图，AddSubview 挂进容器。
        if (virtualView.AttachNativeControl() is not UIKit.UIView nativeView) return;

        container.AddSubview(nativeView);
        _nativeView = nativeView;
    }

    protected override void DisconnectHandler(INativeViewHost virtualView, PlatformView<UIKit.UIView> platformView)
    {
        if (platformView.View is not { } container) return;

        if (_nativeView is { } nativeView)
        {
            nativeView.RemoveFromSuperview();
            _nativeView = null;
        }

        // Detach：跑子类销毁钩子（标准 detach 生命周期）。
        virtualView.DetachNativeControl();
    }

    UIKit.UIView? _nativeView;

    static void MapSetFrame(INativeViewHostHander viewHandler, INativeViewHost virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var container = viewHandler.PlatformView?.View as UIKit.UIView;
        if (container is null) return;

        var frame = new CGRect(rect.X, rect.Y, rect.Width, rect.Height);
        if (container.Frame != frame) container.Frame = frame;

        // 内嵌视图从容器 (0,0) 起填满槽位。
        if (((NativeViewHostHandler)viewHandler)._nativeView is { } nativeView)
        {
            var childFrame = new CGRect(0d, 0d, rect.Width, rect.Height);
            if (nativeView.Frame != childFrame) nativeView.Frame = childFrame;
        }
    }
}
