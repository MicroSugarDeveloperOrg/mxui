using Gtk;
using MicroSugar.Mxui.Hosting;
using INativeViewHostHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.Hosting.INativeViewHost, MicroSugar.Mxui.PlatformView<Gtk.Box>>;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// <see cref="INativeViewHost"/> 的 GTK4 落地：宿主容器与 PanelHandler 同款
///（<c>Layout.Widget</c>，一个 <see cref="Gtk.Box"/>），工厂创建的原生
/// <see cref="Gtk.Widget"/> 经 <c>Append</c> 挂进容器，<c>SetSizeRequest</c> 填满布局槽。
///
/// <para>
/// <b>生命周期（标准 attach/detach 生命周期）</b>：Connect → Attach（工厂钩子）→ Append；
/// Disconnect → Remove → Detach（销毁钩子）。
/// </para>
///
/// <para>
/// <b>airspace 诚实条款</b>：内嵌区域是原生 widget 的
/// 绘制领地 —— mxui 的 Drawing 内容画不到它上面、对它做 clip/变换一律无效。
/// </para>
///
/// <para>
/// <b>类型不符静默降级</b>：工厂返回的视图不是 <see cref="Gtk.Widget"/>
///（跨类型注入属编程错误）时，宿主保持空占位 —— 映射链绝不抛。
/// </para>
/// </summary>
public class NativeViewHostHandler : ViewHandler<INativeViewHost, PlatformView<Box>>, INativeViewHostHander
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

    protected override PlatformView<Box> CreatePlatformElement()
    {
        var widget = new Layout().Widget;
        return new PlatformView<Box>(widget, widget.Handle.DangerousGetHandle(), widget.Dispose);
    }

    protected override void ConnectHandler(INativeViewHost virtualView, PlatformView<Box> platformView)
    {
        if (platformView.View is not { } box) return;

        // Attach：跑子类工厂钩子创建原生 widget，Append 进容器。
        if (virtualView.AttachNativeControl() is not Widget widget) return;

        box.Append(widget);
        _child = widget;
    }

    protected override void DisconnectHandler(INativeViewHost virtualView, PlatformView<Box> platformView)
    {
        if (platformView.View is not { } box) return;

        if (_child is { } child)
        {
            Gtk4RetiredWidgets.Retire(child);
            box.Remove(child);
            _child = null;
        }

        // Detach：跑子类销毁钩子（标准 detach 生命周期）。
        virtualView.DetachNativeControl();
    }

    Widget? _child;

    static void MapSetFrame(INativeViewHostHander viewHandler, INativeViewHost virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var box = viewHandler.PlatformView?.View as Box;
        if (box is null) return;

        // ① 容器自己落布局槽；② 内嵌 widget 从容器 (0,0) 起填满槽位。
        box.SetSizeRequest(Dpi.ToGtkSize(rect.Width, box), Dpi.ToGtkSize(rect.Height, box));
        GtkFrameHosts.From(box.Parent)?.SetChildFrame(box, rect);

        if (((NativeViewHostHandler)viewHandler)._child is { } child)
            child.SetSizeRequest(Dpi.ToGtkSize(rect.Width, box), Dpi.ToGtkSize(rect.Height, box));
    }
}
