using MicroSugar.Mxui.Hosting;
using INativeViewHostHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.Hosting.INativeViewHost, MicroSugar.Mxui.PlatformView<System.Windows.Forms.Panel>>;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// <see cref="INativeViewHost"/> 的 WinForms 落地：宿主容器 <see cref="Panel"/>，
/// 应用工厂创建的原生 <see cref="Control"/> 以 <c>Dock.Fill</c> 挂进来 ——
/// 布局槽（SetFrame）驱动容器，容器驱动子控件，天然满足填充同步。
///
/// <para>
/// <b>生命周期（标准 attach/detach 生命周期）</b>：Connect →
/// <see cref="INativeViewHost.AttachNativeControl"/>（跑子类工厂钩子）→ 嵌进容器；
/// Disconnect → 移出容器 → <see cref="INativeViewHost.DetachNativeControl"/>
/// （跑子类销毁钩子）。
/// </para>
///
/// <para>
/// <b>airspace 诚实条款</b>：内嵌区域是一块真实 HWND ——
/// mxui 的自绘内容画不到它上面、对它做 clip/变换一律无效；这是一条物理事实，
/// 不是实现缺口。
/// </para>
///
/// <para>
/// <b>类型不符静默降级</b>：工厂返回的视图不是 <see cref="Control"/>
///（跨类型注入属编程错误）时，宿主保持空占位 —— 映射链绝不抛。
/// </para>
/// </summary>
public class NativeViewHostHandler : ViewHandler<INativeViewHost, PlatformView<Panel>>, INativeViewHostHander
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

    protected override PlatformView<Panel> CreatePlatformElement()
    {
        var panel = new Panel();
        return new PlatformView<Panel>(panel, panel.Handle, panel.Dispose);
    }

    protected override void ConnectHandler(INativeViewHost virtualView, PlatformView<Panel> platformView)
    {
        if (platformView.View is not { } panel) return;

        // Attach：跑子类工厂钩子创建原生视图，Dock.Fill 挂进容器（填充同步由此完成）。
        if (virtualView.AttachNativeControl() is not Control control) return;

        control.Dock = DockStyle.Fill;
        panel.Controls.Add(control);
        _mounted = control;
    }

    protected override void DisconnectHandler(INativeViewHost virtualView, PlatformView<Panel> platformView)
    {
        if (platformView.View is not { } panel) return;

        if (_mounted is { } mounted)
        {
            panel.Controls.Remove(mounted);
            _mounted = null;
        }

        // Detach：跑子类销毁钩子（标准 detach 生命周期）。
        virtualView.DetachNativeControl();
    }

    Control? _mounted;

    static void MapSetFrame(INativeViewHostHander viewHandler, INativeViewHost virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var panel = viewHandler.PlatformView?.View as Panel;
        if (panel is null) return;

        int x = Dpi.ToDevice(panel, rect.X);
        int y = Dpi.ToDevice(panel, rect.Y);
        int w = Dpi.ToDevice(panel, rect.Width);
        int h = Dpi.ToDevice(panel, rect.Height);
        if (panel.Location != new System.Drawing.Point(x, y)) panel.Location = new System.Drawing.Point(x, y);
        if (panel.Size != new System.Drawing.Size(w, h)) panel.Size = new System.Drawing.Size(w, h);
    }
}
