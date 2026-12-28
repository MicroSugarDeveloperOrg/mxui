using MicroSugar.Mxui.GTK.Native.Gtk;

using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// Bridges GTK's request/allocation cycle to the layout calculated by Core.
/// Allocated child frames never become GTK size requests, so growing a window
/// cannot raise its future minimum size.
///
/// <para>
/// 本类实现 <see cref="IGtkFrameHost"/>：它是 Core 的 Panel / StackPanel / Grid 在 GTK3 上的
/// 唯一宿主，"接纳一个子元素帧"是它的固有职责。实现接口并登记到
/// <see cref="GtkFrameHosts"/> 之后，控件 handler 就能用"父能不能接纳帧"统一处理，
/// 不必再写 <c>parent is Layout</c> 这种类型嗅探。
/// </para>
///
/// <para>
/// <b>公开面上看不到这个接口</b>：<see cref="IGtkFrameHost"/> 是 <c>internal</c>，且这里是
/// <b>显式实现</b>，所以对外 <see cref="Layout"/> 就是一个普通 <c>Container</c>，
/// "能接纳子元素帧"属于框架内部约定而非对外契约。这不是绕开了可见性规则，而是刻意的内部分工 ——
/// 理由见 <see cref="IGtkFrameHost{TChild}"/> 的注释。
/// </para>
/// </summary>
public sealed class Layout : Widget, IGtkFrameHost
{
    private readonly Native.Gtk.LayoutContainer _container;
    private readonly Native.Gdk.EventSignal _draw;
    private readonly Native.Gdk.WidgetSignal _allocation;
    // A DIP frame can stay identical while its GTK-pixel allocation changes
    // when the window crosses monitors. Cache the density used with the frame.
    private readonly Dictionary<IntPtr, (Rect Frame, double Factor)> _frames = new();
    private bool _allocating;
    private double _allocatedFactor;
    private Point _allocatedOrigin;

    internal IPanel? VirtualView { get; set; }

    /// <summary>
    /// 本容器当前是否"有自己该画的 CSS 外观"（背景与/或边框）。
    ///
    /// 装着外观 CSS 时由 <c>PanelHandler</c> 置 <c>true</c>、撤下时置回 <c>false</c>。
    /// 之所以要一个显式开关而不是无条件渲染：<c>StyleContext.RenderBackground</c> /
    /// <c>RenderFrame</c> 渲染的是"这个节点当前样式里的背景与边框"，
    /// 主题给 <c>widget</c> 节点留的默认外观也会被一起画出来。
    /// 没有填充与边框意图时就不该动它。
    /// </summary>
    internal bool PaintsAppearance { get; set; }

    /// <summary>
    /// 手势事件宿主。<see cref="IGestureTarget"/> 由 Core 侧视图实现，
    /// 在 Connect/Disconnect 时绑定/解绑。为 null 时所有手势回调静默短路。
    /// </summary>
    internal IGestureTarget? GestureOwner { get; set; }

    public Layout() : base(Native.Gtk.LayoutContainer.Create(), Native.NativeOwnership.Transfer)
    {
        _container = Native.Gtk.LayoutContainer.For(Handle);
        _draw = new Native.Gdk.EventSignal(Handle, "draw", OnDrawn, after: false);
        _allocation = new Native.Gdk.WidgetSignal(Handle, _ => OnSizeAllocated());

        // 把自己登记成"能接纳子元素帧的容器"。键是 this —— 承载子元素的就是这个
        // Container 自身，而子元素的 Widget.Parent 也正是它，两边是同一个对象。
        GtkFrameHosts.Register(this, this);
        DisposeOnDestroy(GtkPeers.Report);
        Native.GtkThread.Initialize();
        // The native destroy closure owns the gestures but must not root the peer.
        var weak = new WeakReference<Layout>(this);
        _container.Removed = child => { if (weak.TryGetTarget(out var layout)) layout._frames.Remove(child); };
        IGestureTarget? Target() => weak.TryGetTarget(out var layout) ? layout.GestureOwner : null;
        var gestures = new Native.Gtk.Gestures(Handle,
            scale => Target()?.OnPinch(new GestureEventArgs { Scale = scale }),
            angle => Target()?.OnRotate(new GestureEventArgs { Rotation = angle * (180.0 / Math.PI) }),
            (x, y) => Target()?.OnPan(new GestureEventArgs { DeltaX = x, DeltaY = y }),
            () => Target()?.OnLongPress(new GestureEventArgs()));
        Native.Callbacks.ConnectSimple(Handle, "destroy", new Native.Callbacks.Operation(
            (_, _) => gestures.Dispose(), GtkPeers.Report), after: true);
    }

    private bool OnDrawn(IntPtr cr)
    {
        if (PaintsAppearance)
        {
            var allocation = Native.Gtk.Allocation.Size(Handle);
            if (allocation.Width > 0 && allocation.Height > 0)
            {
                var style = Native.Abi.gtk_widget_get_style_context(Handle);
                Native.Abi.gtk_render_background(style, cr, 0d, 0d, allocation.Width, allocation.Height);
                Native.Abi.gtk_render_frame(style, cr, 0d, 0d, allocation.Width, allocation.Height);
            }
        }

        return false; // Continue with GtkContainer drawing.
    }

    bool IGtkFrameHost.RequestsChildSize => false;

    void IGtkFrameHost<Widget>.SetChildFrame(Widget child, Rect frame) => SetChildFrame(child, frame);

    internal void SetChildFrame(Widget child, Rect frame)
    {
        // 只接纳真正挂在本容器上的子元素。这一步把"路径错误"和"容器不接纳"两类
        // 情况分开：前者被静默挡掉，后者由调用方的能力查询在更早一步挡掉。
        if (!_container.Children.Contains(child.Handle)) return;
        double factor = Dpi.FactorOf(this);
        if (_frames.TryGetValue(child.Handle, out var previous) &&
            !RequiresReallocation(previous.Frame, previous.Factor, frame, factor)) return;
        _frames[child.Handle] = (frame, factor);
        ChildFrameChanged?.Invoke();
        if (!_allocating)
        {
            Native.Abi.gtk_widget_queue_resize(Handle);
            Native.Abi.gtk_widget_queue_draw(Handle);
        }
    }

    /// <summary>Raised after a child receives a different frame. The title host uses it because
    /// GTK drops a resize that is queued while the window is being allocated.</summary>
    internal Action? ChildFrameChanged { get; set; }

    internal static bool RequiresReallocation(Rect previousFrame, double previousFactor,
        Rect frame, double factor)
        => previousFrame != frame || Math.Abs(previousFactor - factor) >= 0.001;

    /// <summary>
    /// 把已挂在本容器上的子元素挪到指定位置。
    ///
    /// <para>
    /// <b>调用约定</b>：<paramref name="index"/> 是在<b>移除 <paramref name="child"/>
    /// 之后</b>、<b>插入之前</b>的目标位置，取值范围 <c>[0, Children.Count - 1]</c>
    /// （即移除后的列表长度）。<c>PanelHandler.MapAdd</c> 的用法"先 Add 再 MoveChildTo"
    /// 恰好满足这个约定。
    /// </para>
    ///
    /// <para>
    /// 顺序即绘制层次：<c>LayoutContainer.Children</c> 的顺序就是 <c>ForAll</c> 回调顺序，
    /// 也就是 GTK 绘制子元素的顺序。详见 <see cref="LayoutCommands.Insert"/>。
    /// </para>
    /// </summary>
    internal void MoveChildTo(Widget child, int index)
    {
        _container.Move(child.Handle, index);
        Native.Abi.gtk_widget_queue_resize(Handle);
    }

    // Keep the unrounded origin across consecutive windowless Layouts. A native
    // container (e.g. a scroller) starts a new coordinate space.
    private Point LogicalOrigin()
    {
        if (GtkPeers.Parent(this) is not Layout parent ||
            !parent._frames.TryGetValue(Handle, out var stored)) return Point.Zero;
        return new Point(parent._allocatedOrigin.X + stored.Frame.X,
            parent._allocatedOrigin.Y + stored.Frame.Y);
    }

    internal static (int X, int Y, int Width, int Height) RoundFrame(Rect frame, double factor)
    {
        var x = RoundEdges(frame.X, frame.Width, factor);
        var y = RoundEdges(frame.Y, frame.Height, factor);
        return (x.Start, y.Start, x.Length, y.Length);
    }

    internal static (int Start, int Length) RoundEdges(double start, double length, double factor)
    {
        var first = Dpi.PositionToPixelAtFactor(start, factor);
        var last = Dpi.PositionToPixelAtFactor(start + length, factor);
        return (first, (int)Math.Min(int.MaxValue, Math.Max(0L, (long)last - first)));
    }

    /// <summary>
    /// 把 Core 记下的 frame 逐个子控件落下去。
    ///
    /// <para>
    /// <b>⚠️ 本方法会故意把子控件摆到容器自己的 allocation 之外</b>
    /// （Core 允许子视图越界，见 <see cref="IView.ClipToBounds"/> 里"三件事"的第三层），
    /// 而这<b>违反</b> GTK3 的 clip 契约。<c>gtk_widget_set_clip</c> 的官方原文（3.14+）：
    /// <i>"The clip set should be the area that widget draws on. If widget is a GtkContainer,
    /// the area must contain all children's clips. If this function is not called by widget
    /// during a ::size-allocate handler, the clip will be set to widget's allocation."</i>
    /// </para>
    ///
    /// <para>
    /// 也就是说：<b>框架从来不会调用 <c>gtk_widget_set_clip</c></b>，
    /// 于是 GTK 把本容器的 clip 设成它自己的 allocation；而此时我们又把子控件摆到了
    /// 那个区域外面 ⇒ 越界部分的绘制<b>未定义</b>。实测表现是同一份几何在
    /// "完整 / 空白 / 裁掉"三种结果之间摇摆 —— 用户报的"点一个按钮另一个消失"就是这个。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不去"修"这个契约</b>：框架的立场是"越界是设计内的常态"
    /// （<c>Canvas</c> 的绝对定位越界是合法用法），所以正确解法<b>不是</b>把子控件拉回容器内，
    /// 而是让 <see cref="IView.ClipToBounds"/> 的默认值 <c>true</c> 把这个语义<b>写明</b> ——
    /// 明确声明"越界就该被裁"，与 WinForms / Wasm / Android 一侧对齐。
    /// ⚠️ 注意这**只是声明**（GTK3 桥的 <c>SetClipToBounds</c> 两个方向都是无操作），
    /// 所以"三种表现"是否真的消失要真机复跑才能确认 —— 见该实现里的两种可能。
    /// 那两条"让越界确定可见"的路都实测不通（<c>SetClip(并集)</c> 会让子控件零次 draw；
    /// 自研容器自带 <c>GdkWindow</c> 不重写 <c>OnRealize</c> 会 abort 进程），
    /// 详见 <c>Handlers.PanelHandler</c> 里 <c>SetClipToBounds</c> 的实现。
    /// </para>
    ///
    /// <para>
    /// <b>所以：不要</b>为了"合上 GTK 的契约"而在这里给 <c>gtk_widget_set_clip</c> 传并集区域 ——
    /// 实测那样做会让子控件<b>零次 draw</b>（落进"空白"那一态），比现状更坏。
    /// </para>
    /// </summary>
    internal void OnSizeAllocated()
    {
        var allocation = Native.Gtk.Allocation.Bounds(Handle);
        double factor = Dpi.FactorOf(this);
        bool densityChanged = _allocatedFactor > 0 && Math.Abs(_allocatedFactor - factor) >= 0.001;
        _allocatedFactor = factor;
        _allocatedOrigin = LogicalOrigin();
        // Retain GTK's actual allocation offset, including native scrolling.
        var offsetX = allocation.X - Dpi.PositionToPixelAtFactor(_allocatedOrigin.X, factor);
        var offsetY = allocation.Y - Dpi.PositionToPixelAtFactor(_allocatedOrigin.Y, factor);
        _allocating = true;
        try
        {
            foreach (var child in _container.Children)
            {
                if (!_frames.TryGetValue(child, out var stored)) continue;
                var frame = stored.Frame;

                // Round shared edges once in the same coordinate space. Do not
                // clamp negative positions or intentional overflow to the parent.
                var origin = new Point(_allocatedOrigin.X + frame.X, _allocatedOrigin.Y + frame.Y);
                var horizontal = RoundEdges(origin.X, frame.Width, factor);
                var vertical = RoundEdges(origin.Y, frame.Height, factor);
                Native.Gtk.Allocation.Apply(child, offsetX + horizontal.Start, offsetY + vertical.Start,
                    horizontal.Length, vertical.Length);

                // GTK may skip size-allocate when only the fractional origin changed.
                // The nested layout's own bounds can be unchanged while a child edge moved.
                if (GtkPeers.Find(child) is Layout nested && !nested._allocating &&
                    (!nested._allocatedOrigin.Equals(origin) || nested._allocatedFactor != factor) &&
                    Native.Abi.gtk_widget_get_mapped(child) != 0)
                    nested.OnSizeAllocated();
            }
        }
        finally { _allocating = false; }

        // This windowless container draws into its ancestor Gdk.Window. Once
        // children have moved to their new pixel allocations, their old pixels
        // can lie outside the new child clips. Damage the shared surface now,
        // not only before GTK performs the asynchronous allocation.
        if (densityChanged)
        {
            var surface = GtkPeers.Surface(this);
            if (surface != IntPtr.Zero) Native.Gdk.WindowSurface.Invalidate(surface);
        }
    }
}

