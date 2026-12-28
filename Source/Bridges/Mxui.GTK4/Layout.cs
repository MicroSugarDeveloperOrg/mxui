using System.Runtime.CompilerServices;
using Gtk;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// Connects GTK4 measurement and allocation to Core's layout.
///
/// <para>
/// 本类实现 <see cref="IGtkFrameHost"/>：它是 Core 的 Panel / StackPanel / Grid 在 GTK4 上的
/// 唯一宿主，"接纳一个子元素帧"是它的固有职责。实现接口并登记到
/// <see cref="GtkFrameHosts"/> 之后，控件 handler 就能用"父能不能接纳帧"统一处理，
/// 不必再写 <c>Layout.From(parent)</c> 这种类型嗅探。
/// </para>
///
/// <para>
/// <b>公开面上看不到这个接口</b>：<see cref="IGtkFrameHost"/> 是 <c>internal</c>，且这里是
/// <b>显式实现</b>，所以对外 <see cref="Layout"/> 就是一个普通宿主类，"能接纳子元素帧"属于
/// 框架内部约定而非对外契约。这不是绕开了可见性规则，而是刻意的内部分工 ——
/// 理由见 <see cref="IGtkFrameHost{TChild}"/> 的注释。
/// </para>
/// </summary>
public sealed class Layout : IGtkFrameHost
{
    private static readonly ConditionalWeakTable<Box, Layout> Hosts = new();
    // GTK keeps these function pointers for the layout manager's lifetime, but the GIR
    // annotations say scope="call". GirCore 0.8.1's CustomLayout.New therefore creates
    // temporary native delegate wrappers which become collectible after New returns.
    // Root the actual wrappers (not just their managed callbacks) for the process lifetime.
    // They dispatch by widget and never capture a Layout, so individual hosts can still die.
    private static readonly Gtk.Internal.CustomRequestModeFuncCallHandler RequestModeCallback =
        new(_ => Gtk.SizeRequestMode.ConstantSize);
    private static readonly Gtk.Internal.CustomMeasureFuncCallHandler MeasureCallback = new(MeasureWidget);
    private static readonly Gtk.Internal.CustomAllocateFuncCallHandler AllocateCallback =
        new((widget, width, height, baseline) => From(widget)?.Allocate(widget, width, height, baseline));
    private readonly Dictionary<Widget, Rect> _frames = new();
    private bool _allocating;

    public Box Widget { get; }
    internal IPanel? VirtualView { get; set; }
    internal Action<int, int>? SizeAllocated { get; set; }

    /// <summary>
    /// 「内容尺寸」—— 只有 ScrollViewer 会设它。
    ///
    /// <para>
    /// 本容器的 <see cref="Measure"/> 平时写死返回 1，也就是<b>从不自报大小</b>
    /// （Core 的布局结果由父容器在分配时给下来，不需要 GTK 反向测量）。
    /// 但 <c>ScrollViewer</c> 是唯一的例外：原生滚动容器必须知道"内容有多大"才能算出滚动范围，
    /// 而这个数只能由宿主自己报出去 —— 这是本平台"内容尺寸通道"的出口。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不用 <c>SetSizeRequest</c></b>：GTK3 桥那边实测过，尺寸请求确实能把
    /// <c>upper</c> 撑到 1200（有阴性对照）。但本版本宿主的大小完全由
    /// <see cref="Measure"/> 决定，尺寸请求会不会被 GTK 叠加到上面<b>没测过</b>
    /// （隔离探针在 PyGObject 的 <c>CustomLayout</c> 委托上直接 SIGILL，见当日日志），
    /// 于是走"自己报出来"这条路，不依赖那条叠加语义。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 报出去时必须同时抬 <c>minimum</c></b>（2026-09-17 修）：只抬 <c>natural</c> 的话
    /// <c>ScrolledWindow</c> 的 <c>upper</c> 会恒等于 <c>page_size</c>，滚动条不出现、
    /// 程序化滚动也无效。原因与三条备选路的实测数据写在 <see cref="Measure"/> 里。
    /// </para>
    /// </summary>
    int _contentWidth = -1;
    int _contentHeight = -1;

    /// <summary>设内容尺寸；传 <c>-1</c> 表示"不自报"（回到写死的 1）。</summary>
    internal void SetContentSize(int width, int height)
    {
        if (_contentWidth == width && _contentHeight == height) return;
        _contentWidth = width;
        _contentHeight = height;
        Widget.QueueResize();
    }

    public Layout()
    {
        Widget = Box.New(Gtk.Orientation.Vertical, 0);
        Hosts.Add(Widget, this);
        // Use the binding's native entry point with the rooted wrappers above. The returned
        // pointer transfers ownership to the managed wrapper exactly once.
        var manager = Gtk.Internal.CustomLayout.New(
            RequestModeCallback.NativeCallback, MeasureCallback.NativeCallback, AllocateCallback.NativeCallback);
        Widget.SetLayoutManager(CustomLayout.NewFromPointer(manager, ownsHandle: true));

        // 把自己登记成"能接纳子元素帧的容器"。键是 Widget 而不是 this ——
        // 承载子元素的是 Widget，子元素的 Widget.Parent 也正是它，两边必须是同一个对象。
        GtkFrameHosts.Register(Widget, this);
    }

    internal static Layout? From(Widget? widget)
        => widget is Box box && Hosts.TryGetValue(box, out var host) ? host : null;

    private static void MeasureWidget(Widget widget, Gtk.Orientation orientation, int forSize,
        out int minimum, out int natural, out int minimumBaseline, out int naturalBaseline)
    {
        minimum = natural = 1;
        minimumBaseline = naturalBaseline = -1;
        From(widget)?.Measure(widget, orientation, forSize,
            out minimum, out natural, out minimumBaseline, out naturalBaseline);
    }

    void IGtkFrameHost<Widget>.SetChildFrame(Widget child, Rect frame) => SetChildFrame(child, frame);

    internal void Add(Widget child, int index)
    {
        if (index < 0)
        {
            child.SetParent(Widget);
            return;
        }

        Widget? previous = null;
        for (var i = 0; i < index; i++)
        {
            var next = previous is null ? Widget.GetFirstChild() : previous.GetNextSibling();
            if (next is null) break;
            previous = next;
        }
        child.InsertAfter(Widget, previous!);
    }

    internal void Remove(Widget child)
    {
        _frames.Remove(child);
        Gtk4RetiredWidgets.Retire(child);
        child.Unparent();
    }

    internal void Clear()
    {
        while (Widget.GetFirstChild() is { } child) Remove(child);
    }

    internal void SetChildFrame(Widget child, Rect frame)
    {
        // 只接纳真正挂在本容器上的子元素。这一步把"路径错误"和"容器不接纳"两类
        // 情况分开：前者被静默挡掉，后者由调用方的能力查询在更早一步挡掉。
        if (child.Parent != Widget) return;
        if (_frames.TryGetValue(child, out var old) && old == frame) return;
        _frames[child] = frame;
        if (!_allocating) Widget.QueueAllocate();
    }

    private void Measure(Widget widget, Gtk.Orientation orientation, int forSize,
        out int minimum, out int natural, out int minimumBaseline, out int naturalBaseline)
    {
        var content = orientation == Gtk.Orientation.Horizontal ? _contentWidth : _contentHeight;

        // ⚠️ minimum 与 natural 必须同值 —— 实测取证，勿改回"只报 natural"（2026-09-17 修）。
        //
        // GTK4 的 ScrolledWindow 用子控件的 **minimum** 当滚动范围上界。只把内容尺寸报成 natural、
        // minimum 写死 1，upper 就会恒等于 page_size（实测 261=261）：滚动条不显示、SetValue 也不动，
        // 表现为"滚动完全无效"—— 这正是本桥第一版的现象。
        //
        // 另两条"看起来更合适"的路实测都不可用，别再试：
        //   propagate-natural-height = true → upper 仍 261，完全无效（natural 不参与上界）；
        //   min-content-height = 1200        → upper 变 1200，但 page_size 也变 1200
        //                                     （它抬的是 ScrolledWindow 自己的 minimum，视口被一起撑大），
        //                                     可滚范围还是 0。
        // 三条路一起测的证据见 scrollviewer-probe/Gtk4ScrollProbe。
        minimum = natural = content >= 0 ? content : 1;
        minimumBaseline = naturalBaseline = -1;
    }

    private void Allocate(Widget widget, int width, int height, int baseline)
    {
        _allocating = true;
        try
        {
            SizeAllocated?.Invoke(width, height);

            for (var child = Widget.GetFirstChild(); child is not null; child = child.GetNextSibling())
            {
                if (!_frames.TryGetValue(child, out var frame)) continue;

                // 位置与尺寸都重申一遍，且用的是同一份 frame（ButtonHandler.MapSetFrame
                // 也记了同一份）—— 谁后跑结果都一样，不会互相打架。
                //
                // 位置必须作为 translate 变换传给 child.Allocate：GTK4 没有"设置子元素坐标"
                // 这种 API，Allocate 的第四个参数是唯一能把位置传下去的入口。
                //
                // 只重申尺寸而漏掉位置，子控件就会落回父的局部原点 (0,0) ——
                // 多个控件全部堆在左上角互相覆盖，看起来像"按钮消失了"。
                var point = new Graphene.Point().Init((float)Dpi.ToGtk(frame.X, child), (float)Dpi.ToGtk(frame.Y, child));
                // Native CSS can impose a larger minimum than a compressed Core
                // grid slot. Do not ask GTK to measure height at an illegal width.
                child.GetPreferredSize(out var minimum, out _);
                child.Allocate(Math.Max(minimum.Width, Dpi.ToGtkSize(frame.Width, child)),
                    Math.Max(minimum.Height, Dpi.ToGtkSize(frame.Height, child)), -1,
                    Gsk.Transform.New().Translate(point));
            }
        }
        finally { _allocating = false; }
    }

}
