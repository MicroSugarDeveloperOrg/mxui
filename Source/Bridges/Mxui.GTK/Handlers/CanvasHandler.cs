using MicroSugar.Mxui.GTK.Native.Gtk;
using ICanvasHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ICanvas, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Native.Gtk.Fixed>>;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// Canvas 的 GTK3 宿主。
///
/// <para>
/// 与 <see cref="PanelHandler"/> 的关键差别：<see cref="Fixed"/> 自己就管定位，
/// 所以这里<b>不需要</b> <c>SetChildFrame</c> 记账、不需要 <c>_frames</c> 字典、
/// 不需要 <c>QueueResize</c> 编排 —— 直接调 <c>Fixed.Put</c>/<c>Move</c> 就到位了。
/// 这正是选用平台原生容器的收益：GTK 替我们扛掉了全部协商细节。
/// </para>
///
/// <para>
/// 与 <see cref="PanelHandler"/> 的相同点：容器自己<b>同样</b>是别人的子视图，
/// 所以它也收到 <c>SetFrame</c>（携带"相对父容器"的 rect）。GTK3 里位置由
/// 父容器的 <c>OnSizeAllocated</c> 通过 <c>SizeAllocate</c> 落地，
/// 所以自身的 SetFrame 只需转交给父的 <c>SetChildFrame</c> 记账即可 ——
/// 与 <see cref="PanelHandler.MapSetFrame"/> 完全一致。
/// </para>
/// </summary>
public class CanvasHandler : ViewHandler<ICanvas, PlatformView<Native.Gtk.Fixed>>, ICanvasHandler, IClipBoundsSetter
{
    public CanvasHandler() : base(PanelMapper, PanelCommandMapper) { }

    /// <summary>
    /// Canvas 宿主的 <see cref="IView.ClipToBounds"/>：<b>两个方向都是无操作</b>。
    ///
    /// <para>
    /// 与 <see cref="PanelHandler"/> 同源（GTK3 的裁剪免费且稳定：未声明 clip 时
    /// 每个控件的 clip 就等于自己的 allocation），所以这里不重复那段推导，
    /// 只说明 Canvas 这一侧的特殊之处：宿主是 <see cref="Fixed"/>，
    /// 而它<b>恰好是框架里唯一允许"不消费 index"的容器</b>
    ///（只有 <c>Put</c>/<c>Move</c>，没有 index/reorder API）。
    /// 两者的共同后果是同一个：<b>宿主里子控件的摆放与叠序由 GTK 决定，
    /// 我们只能保证"几何落在宿主内"的那部分行为是确定的</b> ——
    /// 这也正是 <see cref="IView.ClipToBounds"/> 默认取 <c>true</c> 的理由。
    /// </para>
    ///
    /// <para>
    /// 详尽的实测数字、GTK 的 clip 契约原文、以及 <c>false</c> 那两条死路
    /// 都记在 <see cref="PanelHandler"/> 的同名实现上（一处写全，避免两份说明漂移）。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // 与 PanelHandler 一样：两个方向都无事可做（true 是 GTK3 的默认行为，
        // false 没有已验证路径）。此处保留空实现是为了让"本桥考虑过这件事"可查。
    }

    public static IPropertyMapper<ICanvas, ICanvasHandler> PanelMapper = new PropertyMapper<ICanvas, ICanvasHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IView.Width)] = MapSize,
        [nameof(IView.Height)] = MapSize,
    };

    public static ICommandMapper<ICanvas, ICanvasHandler> PanelCommandMapper = new CommandMapper<ICanvas, ICanvasHandler>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.Add] = MapAdd,
        [LayoutCommands.Insert] = MapAdd,
        [LayoutCommands.Remove] = MapRemove,
        [LayoutCommands.Clear] = MapClear,
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<Native.Gtk.Fixed> CreatePlatformElement()
    {
        Native.GtkThread.Initialize();
        var native = new Native.Gtk.Fixed();
        try { return new GtkPlatformView<Native.Gtk.Fixed>(CanvasHost.Create(native)); }
        catch { native.Dispose(); throw; }
    }

    protected override void ConnectHandler(ICanvas virtualView, PlatformView<Native.Gtk.Fixed> platformView) { }

    protected override void DisconnectHandler(ICanvas virtualView, PlatformView<Native.Gtk.Fixed> platformView)
    {
        if (platformView.Peer<Fixed>() is not { } host) return;
        if (host.LiveHandle != IntPtr.Zero) Native.Gtk.ContainerChildren.RemoveExcept(host.Handle);

        // 拆掉"接纳帧"的登记。基类随后会 Dispose 这个 Fixed，
        // 留着登记等于在表里挂一条指向待销毁控件的项。
        CanvasHost.Release(host);
    }

    private static Fixed? GetHost(ICanvasHandler? handler)
        => handler is null ? null : CanvasHost.From(handler.PlatformView.Peer<Fixed>());

    // Fixed 的尺寸请求不会被任何映射使用 —— 它的"最小尺寸"恒为 0，
    // 真实尺寸由父容器的 SizeAllocate 落地（与 Panel/StackPanel/Grid 同一条路径）。
    // 这里保留映射只为在 Width/Height 变化时触发一次重算，让父容器重新分配。
    private static void MapSize(ICanvasHandler handler, ICanvas view) { if (GetHost(handler) is { } host) Native.Abi.gtk_widget_queue_resize(host.Handle); }

    /// <summary>
    /// 把子元素挂到 <see cref="Fixed"/> 上。
    ///
    /// <para>
    /// <b>这里刻意不消费 <see cref="LayoutChildChange.Index"/></b> —— 这是全框架唯一
    /// 被允许的降级点，原因是平台确实没有这个能力：<see cref="Fixed"/> 只提供
    /// <c>Put(child, x, y)</c> / <c>Move(child, x, y)</c>，<b>没有任何索引或重排 API</b>，
    /// 子元素的绘制顺序恒等于添加顺序。GTK4 的 <c>Fixed</c> 同样如此。
    /// </para>
    ///
    /// <para>
    /// 这属于"平台确实不支持"，而非"该做而漏了"（其余 9 个平台都能做，见
    /// <see cref="LayoutCommands.Insert"/> 的契约说明）。之所以可以接受：
    /// Canvas 的子元素位置本来就由 <c>Canvas.SetLeft/Top</c> 的<b>绝对坐标</b>决定，
    /// 不依赖顺序来分位置；层次需求可通过调整 <c>Children</c> 顺序后重新挂载满足。
    /// </para>
    /// </summary>
    private static void MapAdd(ICanvasHandler handler, ICanvas view, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var host = GetHost(handler);
        if (host is null || change.Child.Handler?.PlatformView?.View is not Widget child) return;

        // Fixed.Put 需要坐标，而此刻子元素的 SetFrame 还没到 —— 先用 (0,0) 挂上去，
        // 随后的 MapSetFrame 会把它 Move 到正确位置。
        // 顺序上这是安全的：Core 的 Arrange 里先 Handler.Invoke(SetFrame)（本容器自己）
        // 再 ArrangeOverride（逐个 Arrange 子视图 → 逐个 SetFrame），
        // 而 ViewChildrenCollection.Add 只负责挂载，不涉及定位。
        if (Native.Abi.gtk_widget_get_parent(child.Handle) != host.Handle) Native.Abi.gtk_fixed_put(host.Handle, child.Handle, 0, 0);

        // ★ 运行期挂进来的子控件必须显式 show。
        //
        // 与 <see cref="Layout.OnAdded"/> 是同一个 GTK3 陷阱的另一处落点 —— <see cref="Fixed"/>
        // 不是 <see cref="Layout"/>，子元素不经过那一行。GTK3 的"可见"是一个**存下来的标志位**，
        // 祖先的 <c>gtk_widget_show_all()</c> 只对**调用那一刻已经在树上**的子控件生效；
        // 宿主只在启动时 show 过一次（<see cref="ApplicationLifeCycle"/> +
        // <see cref="WindowHandler"/> 的 <c>MapShow</c>），此后 <c>Fixed.Put</c> 进来的子控件
        // 没有任何人再 show 它。而 <c>gtk_widget_size_allocate</c> 对不可见控件**直接返回**，
        // 于是它拿不到 allocation、永不绘制 —— 现象是"Core 的 Children 数得到、屏幕上什么都没有"。
        // 用 ShowAll 而不是 Show：子控件可能是容器（StackPanel / Border）。
        Native.Abi.gtk_widget_show_all(child.Handle);
    }

    private static void MapRemove(ICanvasHandler handler, ICanvas view, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var host = GetHost(handler);
        if (host is null || change.Child.Handler?.PlatformView?.View is not Widget child) return;

        if (Native.Abi.gtk_widget_get_parent(child.Handle) == host.Handle) Native.Abi.gtk_container_remove(host.Handle, child.Handle);
    }

    private static void MapClear(ICanvasHandler handler, ICanvas view, object? args)
    {
        var host = GetHost(handler);
        if (host is null) return;
        Native.Gtk.ContainerChildren.RemoveExcept(host.Handle);
    }

    /// <summary>
    /// 本容器自身的定位：转交给父容器。
    ///
    /// 容器在 Core 里同样是"别人的子视图"，rect 是相对父容器的坐标。
    /// 与 <see cref="PanelHandler.MapSetFrame"/> 走同一条路：**不做父容器类型判断**，
    /// 只问父能不能接纳一个帧。父不需要知道子树里哪个节点是 Fixed。
    /// 详见 <see cref="IGtkFrameHost"/> 的注释。
    /// </summary>
    private static void MapSetFrame(ICanvasHandler handler, ICanvas view, object? args)
    {
        if (args is not Rect frame) return;
        var host = GetHost(handler);
        if (host is null) return;

        GtkFrameHosts.From(GtkPeers.Parent(host))?.SetChildFrame(host, frame);
    }
}
