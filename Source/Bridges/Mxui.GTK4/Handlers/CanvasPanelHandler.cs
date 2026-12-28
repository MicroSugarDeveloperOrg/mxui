using Gtk;
using ICanvasHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ICanvas, MicroSugar.Mxui.PlatformView<Gtk.Fixed>>;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// Canvas 的 GTK4 宿主。
///
/// <para>
/// 与 <see cref="PanelHandler"/> 的关键差别：<see cref="Fixed"/> 自己就管定位，
/// 所以这里<b>不需要</b> <c>SetChildFrame</c> 记账、不需要 <c>_frames</c> 字典、
/// 不需要 <c>QueueAllocate</c> 编排、更不需要定制 <c>CustomLayout</c> 在
/// <c>Allocate</c> 里手搓 <c>Gsk.Transform</c> —— 直接调 <c>Fixed.Put</c>/<c>Move</c>
/// 就到位了。这正是选用平台原生容器的收益：GTK 替我们扛掉了全部协商细节。
/// </para>
///
/// <para>
/// 与 <see cref="PanelHandler"/> 的相同点：容器自己<b>同样</b>是别人的子视图，
/// 所以它也收到 <c>SetFrame</c>（携带"相对父容器"的 rect），
/// 转交给父的 <c>SetChildFrame</c> 记账 —— 与 <see cref="PanelHandler.MapSetFrame"/>
/// 完全一致。父不需要知道子树里哪个节点是 Fixed。
/// </para>
/// </summary>
public class CanvasPanelHandler : ViewHandler<ICanvas, PlatformView<Fixed>>, ICanvasHandler, IClipBoundsSetter
{
    public CanvasPanelHandler() : base(PanelMapper, PanelCommandMapper) { }

    /// <summary>
    /// 最近一次下发的 <see cref="IView.ClipToBounds"/>。初值 <c>null</c> = "还没应用过"。
    /// 可空的理由见 <see cref="PanelHandler"/> 的同名字段（GTK4 的原生默认是"不裁"）。
    /// </summary>
    bool? _clipToBounds;

    /// <summary>
    /// Canvas 宿主的 <see cref="IView.ClipToBounds"/>：<c>Gtk.Widget.SetOverflow</c>。
    ///
    /// <para>
    /// 与 <see cref="PanelHandler"/> 同一条通道，只是宿主从 <c>Box</c> 换成了
    /// <see cref="Fixed"/> —— <c>overflow</c> 是 <c>Gtk.Widget</c> 的属性，两者通吃。
    /// 详尽的语义（含"被裁区域不可交互"这条官方原文）记在
    /// <see cref="PanelHandler"/> 的同名实现上，这里不重复以免两份说明漂移。
    /// </para>
    ///
    /// <para>
    /// <b>Canvas 这一侧尤其需要它</b>：Canvas 是框架里最容易出现"子视图越界"的容器
    ///（绝对定位 + 不按包围盒收缩），而 GTK4 的默认恰好是"不裁"——
    /// 也就是说在本属性落地前，同一个 Canvas 在 GTK4 上溢出可见、在 WinForms/Android/GTK3
    /// 上被裁掉。这正是本属性要消灭的那类分裂。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        if (_clipToBounds == clipToBounds) return;
        _clipToBounds = clipToBounds;

        if (PlatformView?.View is { } widget)
            widget.SetOverflow(clipToBounds ? Overflow.Hidden : Overflow.Visible);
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

    protected override PlatformView<Fixed> CreatePlatformElement()
    {
        var host = CanvasHost.Create();
        return new PlatformView<Fixed>(host, host.Handle.DangerousGetHandle(), host.Dispose);
    }

    protected override void ConnectHandler(ICanvas virtualView, PlatformView<Fixed> platformView) { }

    protected override void DisconnectHandler(ICanvas virtualView, PlatformView<Fixed> platformView)
    {
        if (platformView.View is not { } host) return;
        while (host.GetFirstChild() is { } child) Remove(host, child);

        // 拆掉"接纳帧"的登记。基类随后会 Dispose 这个 Fixed，
        // 留着登记等于在表里挂一条指向待销毁控件的项。
        CanvasHost.Release(host);
    }

    private static Fixed? GetHost(ICanvasHandler? handler)
        => handler is null ? null : CanvasHost.From(handler.PlatformView?.View);

    // Fixed 的尺寸请求不会被任何映射使用 —— 它的"最小尺寸"恒为 0，
    // 真实尺寸由父容器的分配落地（与 Panel/StackPanel/Grid 同一条路径）。
    // 这里保留映射只为在 Width/Height 变化时触发一次重算，让父容器重新分配。
    private static void MapSize(ICanvasHandler handler, ICanvas view) => GetHost(handler)?.QueueResize();

    /// <summary>
    /// 把子元素挂到 <see cref="Fixed"/> 上。
    ///
    /// <para>
    /// <b>这里刻意不消费 <see cref="LayoutChildChange.Index"/></b>：GTK4 的
    /// <see cref="Fixed"/> 与 GTK3 一样只有 <c>Put(child, x, y)</c>，没有索引或重排 API，
    /// 子元素绘制顺序恒等于添加顺序。这是全框架唯一被允许的降级点，
    /// 详细理由与"为什么可以接受"见 GTK3 侧
    /// <c>MicroSugar.Mxui.GTK.CanvasHandler.MapAdd</c> 的注释。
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
        if (child.Parent != host) host.Put(child, 0d, 0d);
    }

    private static void MapRemove(ICanvasHandler handler, ICanvas view, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var host = GetHost(handler);
        if (host is null || change.Child.Handler?.PlatformView?.View is not Widget child) return;

        if (child.Parent == host) Remove(host, child);
    }

    private static void Remove(Fixed host, Widget child) { Gtk4RetiredWidgets.Retire(child); host.Remove(child); }

    private static void MapClear(ICanvasHandler handler, ICanvas view, object? args)
    {
        var host = GetHost(handler);
        if (host is null) return;
        while (host.GetFirstChild() is { } child) Remove(host, child);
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

        GtkFrameHosts.From(host.Parent)?.SetChildFrame(host, frame);
    }
}
