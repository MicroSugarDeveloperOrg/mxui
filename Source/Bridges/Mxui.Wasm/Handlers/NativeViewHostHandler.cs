using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Hosting;
using INativeViewHostHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.Hosting.INativeViewHost, MicroSugar.Mxui.PlatformView<System.Runtime.InteropServices.JavaScript.JSObject>>;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// <see cref="INativeViewHost"/> 的 Wasm 落地：宿主容器 <c>div</c>（与 PanelHandler 同款），
/// 工厂创建的 DOM 元素（<see cref="JSObject"/>）经 <c>AppendChild</c> 挂进来，
/// 内联样式 <c>width/height:100%</c> 填满布局槽。
///
/// <para>
/// <b>生命周期（标准 attach/detach 生命周期）</b>：Connect → Attach（工厂钩子）→ Append；
/// Disconnect → Remove → Detach（销毁钩子）。
/// </para>
///
/// <para>
/// <b>airspace 诚实条款</b>：内嵌区域是原生元素的
/// 合成领地 —— mxui 的 Drawing 内容画不到它上面、对它做 clip/变换一律无效。
/// </para>
///
/// <para>
/// <b>类型不符静默降级</b>：工厂返回的视图不是 <see cref="JSObject"/>
///（跨类型注入属编程错误）时，宿主保持空占位 —— 映射链绝不抛。
/// </para>
/// </summary>
public class NativeViewHostHandler : ViewHandler<INativeViewHost, PlatformView<JSObject>>, INativeViewHostHander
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

    /// <summary>
    /// 建 div 容器：绝对定位 + overflow:hidden —— 与 Button/TextBlock/Image 同一条出生约定。
    /// </summary>
    protected override PlatformView<JSObject> CreatePlatformElement()
    {
        var div = DomApiInterop.CreateElement("div");
        DomApiInterop.SetStyle(div, "position", "absolute");
        DomApiInterop.SetStyle(div, "overflow", "hidden");
        return new PlatformView<JSObject>(div, nint.Zero, div.Dispose);
    }

    protected override void ConnectHandler(INativeViewHost virtualView, PlatformView<JSObject> platformView)
    {
        if (platformView.View is not { } div) return;

        // Attach：跑子类工厂钩子创建 DOM 元素，挂进容器；100% 填充让布局槽尺寸直接生效。
        if (virtualView.AttachNativeControl() is not JSObject element) return;

        DomApiInterop.SetStyle(element, "width", "100%");
        DomApiInterop.SetStyle(element, "height", "100%");
        DomApiInterop.AppendChild(div, element);
        _element = element;
    }

    protected override void DisconnectHandler(INativeViewHost virtualView, PlatformView<JSObject> platformView)
    {
        if (platformView.View is not { } div) return;

        if (_element is { } element)
        {
            DomApiInterop.RemoveChild(div, element);
            _element = null;
        }

        // Detach：跑子类销毁钩子（标准 detach 生命周期）。
        virtualView.DetachNativeControl();
    }

    JSObject? _element;

    static void MapSetFrame(INativeViewHostHander viewHandler, INativeViewHost virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var div = viewHandler.PlatformView?.View as JSObject;
        if (div is null) return;

        var left = $"{rect.X}px";
        var top = $"{rect.Y}px";
        var width = $"{rect.Width}px";
        var height = $"{rect.Height}px";

        if (DomApiInterop.GetStyle(div, "left") != left) DomApiInterop.SetStyle(div, "left", left);
        if (DomApiInterop.GetStyle(div, "top") != top) DomApiInterop.SetStyle(div, "top", top);
        if (DomApiInterop.GetStyle(div, "width") != width) DomApiInterop.SetStyle(div, "width", width);
        if (DomApiInterop.GetStyle(div, "height") != height) DomApiInterop.SetStyle(div, "height", height);
    }
}
