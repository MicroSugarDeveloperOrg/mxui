using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Hosting;
using INativeViewHostHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.Hosting.INativeViewHost, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Layout>>;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// <see cref="INativeViewHost"/> 的 GTK3 落地：宿主容器为桥自定义的 <see cref="Layout"/>
///（与 PanelHandler 同款、<c>IGtkFrameHost</c>），工厂创建的原生 <see cref="Gtk.Widget"/>
/// 经 <c>Add</c> 挂进容器，填充由 <c>SetChildFrame</c> 驱动（DIP→GTK 换算在宿主侧）。
///
/// <para>
/// <b>生命周期（标准 attach/detach 生命周期）</b>：Connect → Attach（工厂钩子）→ Add；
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
public class NativeViewHostHandler : ViewHandler<INativeViewHost, PlatformView<Layout>>, INativeViewHostHander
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

    protected override PlatformView<Layout> CreatePlatformElement()
    {
        var layout = new Layout();
        return new PlatformView<Layout>(layout, layout.Handle, layout.Dispose);
    }

    protected override void ConnectHandler(INativeViewHost virtualView, PlatformView<Layout> platformView)
    {
        if (platformView.View is not { } layout) return;

        // Attach：跑子类工厂钩子创建原生 widget，挂进容器。
        Native.GtkThread.Initialize();
        var widget = virtualView.AttachNativeControl() as Widget;
        if (widget is null) return;

        Native.Abi.gtk_container_add(layout.Handle, widget.Handle);
        _child = widget;
    }

    protected override void DisconnectHandler(INativeViewHost virtualView, PlatformView<Layout> platformView)
    {
        if (platformView.View is not { } layout) return;

        if (_child is { } child)
        {
            if (layout.LiveHandle != IntPtr.Zero && child.LiveHandle != IntPtr.Zero)
                Native.Abi.gtk_container_remove(layout.Handle, child.Handle);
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
        var layout = viewHandler.PlatformView?.View as Layout;
        if (layout is null) return;

        // ① 容器自己落布局槽（尺寸请求 + 相对父容器的帧，与 ButtonHandler 同构）。
        Native.Abi.gtk_widget_set_size_request(layout.Handle, Dpi.ToPixel(rect.Width, layout), Dpi.ToPixel(rect.Height, layout));
        GtkFrameHosts.From(GtkPeers.Parent(layout))?.SetChildFrame(layout, rect);

        // ② 内嵌原生 widget 从容器 (0,0) 起填满槽位。
        if (((NativeViewHostHandler)viewHandler)._child is { } child)
            ((IGtkFrameHost)layout).SetChildFrame(child, new Rect(0d, 0d, rect.Width, rect.Height));
    }
}
