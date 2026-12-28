using Android.Views;
using Android.Widget;
using MicroSugar.Mxui.Hosting;
using AView = global::Android.Views.View;
using INativeViewHostHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.Hosting.INativeViewHost, MicroSugar.Mxui.PlatformView<Android.Widget.FrameLayout>>;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// <see cref="INativeViewHost"/> 的 Android 落地：宿主容器 <see cref="FrameLayout"/>
///（与 PanelHandler 同款），工厂创建的原生 <c>View</c> 以
/// <c>MATCH_PARENT</c> 的 LayoutParams 挂进来 —— 布局槽变化时 FrameLayout 自动
/// 把子视图拉满，无需逐帧同步。
///
/// <para>
/// <b>生命周期（标准 attach/detach 生命周期）</b>：Connect → Attach（工厂钩子）→ AddView；
/// Disconnect → RemoveView → Detach（销毁钩子）。
/// </para>
///
/// <para>
/// <b>airspace 诚实条款</b>：内嵌区域是原生 View 的
/// 绘制领地 —— mxui 的 Drawing 内容画不到它上面、对它做 clip/变换一律无效。
/// </para>
///
/// <para>
/// <b>类型不符静默降级</b>：工厂返回的视图不是 <see cref="AView"/>
///（跨类型注入属编程错误）时，宿主保持空占位 —— 映射链绝不抛。
/// </para>
///
/// <para>
/// <b>⚠️ 未经设备实机验证</b>：与 TextBlockHandler 同一条注记 —— 只有编译期检查。
/// </para>
/// </summary>
public class NativeViewHostHandler : ViewHandler<INativeViewHost, PlatformView<FrameLayout>>, INativeViewHostHander
{
    public NativeViewHostHandler()
        : base(NativeViewHostMapper, NativeViewHostCommandMapper)
    {
    }

    public static IPropertyMapper<INativeViewHost, INativeViewHostHander> NativeViewHostMapper = new PropertyMapper<INativeViewHost, INativeViewHostHander>(ViewHandler.ViewMapper)
    {
    };

    // 上游是平台级 mapper（SetFrame 在里面，含安全区换算）—— Button/TextBox 同款。
    public static ICommandMapper<INativeViewHost, INativeViewHostHander> NativeViewHostCommandMapper = new CommandMapper<INativeViewHost, INativeViewHostHander>(MxuiPlatformCommands.Default)
    {
    };

    protected override PlatformView<FrameLayout> CreatePlatformElement()
    {
        var context = AndroidContext.CurrentActivity
            ?? throw new InvalidOperationException(
                "AndroidContext.CurrentActivity is null. " +
                "Ensure MainActivity.OnCreate sets it before constructing views.");

        var frame = new FrameLayout(context);
        return new PlatformView<FrameLayout>(frame, nint.Zero, frame.Dispose);
    }

    protected override void ConnectHandler(INativeViewHost virtualView, PlatformView<FrameLayout> platformView)
    {
        if (platformView.View is not { } frame) return;

        // Attach：跑子类工厂钩子创建原生 View，MATCH_PARENT 挂进容器（填充自动跟随）。
        if (virtualView.AttachNativeControl() is not AView nativeView) return;

        frame.AddView(nativeView, new FrameLayout.LayoutParams(
            FrameLayout.LayoutParams.MatchParent, FrameLayout.LayoutParams.MatchParent));
        _nativeView = nativeView;
    }

    protected override void DisconnectHandler(INativeViewHost virtualView, PlatformView<FrameLayout> platformView)
    {
        if (platformView.View is not { } frame) return;

        if (_nativeView is { } nativeView)
        {
            frame.RemoveView(nativeView);
            _nativeView = null;
        }

        // Detach：跑子类销毁钩子（标准 detach 生命周期）。
        virtualView.DetachNativeControl();
    }

    AView? _nativeView;
}
