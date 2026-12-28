using MicroSugar.Mxui.GTK.Native.Gtk;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// Canvas 在 GTK3 上的宿主：直接包一个原生的 <see cref="Fixed"/>。
///
/// <para>
/// <b>为什么 Canvas 单独用一个宿主，而 Panel / StackPanel / Grid 仍走自研的
/// <see cref="Layout"/>？</b> 因为三者的定位语义来自两个完全不同的来源：
/// </para>
/// <list type="bullet">
///   <item>
///     <description>
///     Panel / StackPanel / Grid 的子元素位置由 <b>Core 的布局算法</b>算出（求和、分格、扣除
///     Padding……），平台侧只需照着结果摆。这类"结果由我们算"的场景用自研
///     <see cref="Layout"/> 最合适 —— 它只收一串 <c>SetChildFrame</c>，不做任何自己的排布。
///     </description>
///   </item>
///   <item>
///     <description>
///     Canvas 的子元素位置由<b>用户通过附加属性指定</b>（<c>Canvas.SetLeft/Top</c>），
///     Core 只是把它转成一个坐标。GTK 对此有原生容器 <see cref="Fixed"/>，语义一模一样：
///     <c>Put</c>/<c>Move</c> 给绝对坐标、子元素互不推挤、允许重叠。
///     用它比再写一套定制分配逻辑更可靠 —— 尺寸协商、重绘、命中测试全由 GTK 自己管。
///     </description>
///   </item>
/// </list>
///
/// <para>
/// <b>为什么不用 <c>Gtk.Layout</c>？</b> 名字最像（我们的自研类也叫 Layout），但它是
/// "Fixed + 无限滚动区"，需要自己调 <c>SetSize</c> 定虚拟画布大小，
/// 超出部分永远不显示；而且 GTK4 已经把它整个移除了，无法跨版本共用。
/// <see cref="Fixed"/> 才是两个版本都有的那个。
/// </para>
///
/// <para>
/// <b>与 <see cref="IGtkFrameHost"/> 的关系</b>：<see cref="Fixed"/> 是 GTK 的原生类型，
/// 我们改不了它，没法让它自己去 <c>implement</c> 接口。所以这里用
/// <see cref="FixedFrameHost"/> 做一个<b>适配器</b>包住它，由适配器实现接口并登记到
/// <see cref="GtkFrameHosts"/>。这样控件 handler 就能用统一的"父能不能接纳帧"来问，
/// 不必再写 <c>parent is Fixed</c>。
/// </para>
/// </summary>
internal static class CanvasHost
{
    /// <summary>
    /// 建一个 <see cref="Fixed"/>，把它包成 <see cref="IGtkFrameHost"/> 并登记到
    /// <see cref="GtkFrameHosts"/>，供后续 <see cref="From"/> 取回。
    /// </summary>
    internal static Fixed Create(Native.Gtk.Fixed native)
    {
        var fixedWidget = native;
        Hosts.Add(fixedWidget, fixedWidget);

        // 登记「接纳帧」的能力。Fixed 的定位语义与 IGtkFrameHost 完全重合：
        // 收下相对坐标,Move 一下立刻生效,不需要等父容器再跑一趟分配。
        GtkFrameHosts.Register(fixedWidget, new FixedFrameHost(fixedWidget));
        return fixedWidget;
    }

    /// <summary>把 widget 认出来是不是我们建的 <see cref="Fixed"/> 宿主。</summary>
    internal static Fixed? From(Widget? widget)
        => widget is Fixed fixedWidget && Hosts.TryGetValue(fixedWidget, out var host) ? host : null;

    /// <summary>
    /// 释放宿主登记（<c>CanvasPanelHandler.DisconnectHandler</c> 调用）。
    /// 不释放的话表里会留一条指向待销毁控件的悬挂项。
    /// </summary>
    internal static void Release(Fixed fixedWidget)
    {
        GtkFrameHosts.Unregister(fixedWidget);
        Hosts.Remove(fixedWidget);
    }

    // 用 ConditionalWeakTable 而不是 Dictionary：宿主随控件销毁时就该被回收，
    // 用强引用字典会把整棵控件树钉在内存里。这里 value 就是 key 自身，
    // 表的作用仅仅是"标记这是我建的 Fixed"，避免误认用户自己 new 的 Fixed。
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Fixed, Fixed> Hosts = new();

    /// <summary>
    /// <see cref="Fixed"/> 的 <see cref="IGtkFrameHost"/> 适配器。
    ///
    /// <para>
    /// 存在理由见 <see cref="CanvasHost"/> 类注释：原生类型改不了，
    /// 只能用适配器把"Fixed 的 Put/Move"翻译成统一的"接纳帧"能力。
    /// </para>
    ///
    /// <para>
    /// 与 <see cref="Layout.SetChildFrame"/> 的关键差别：这里的位置是<b>立刻落地</b>的
    /// （<c>Move</c> 直接改子元素的绝对坐标），不需要记账等父容器分配；
    /// <see cref="Layout"/> 则必须记账，因为 GTK3 的位置只能在
    /// <c>OnSizeAllocated</c> 里通过 <c>SizeAllocate</c> 落地。
    /// 两种时机都被本接口吸收，调用方无需知道。
    /// </para>
    /// </summary>
    internal sealed class FixedFrameHost(Fixed parent) : IGtkFrameHost
    {
        bool IGtkFrameHost.RequestsChildSize => true;

        void IGtkFrameHost<Widget>.SetChildFrame(Widget child, Rect frame)
        {
            if (Native.Abi.gtk_widget_get_parent(child.Handle) != parent.Handle) return;
            // Some handlers submit directly to the host. GtkFixed uses the child's
            // requisition, so apply both halves of the same rounded frame here.
            var pixels = Layout.RoundFrame(frame, Dpi.FactorOf(child));
            Native.Abi.gtk_widget_set_size_request(child.Handle, pixels.Width, pixels.Height);
            Native.Abi.gtk_fixed_move(parent.Handle, child.Handle, pixels.X, pixels.Y);
        }
    }
}
