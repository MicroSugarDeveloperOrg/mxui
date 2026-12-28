using Gtk;
using MicroSugar.Mxui.Media;
using IScrollViewerHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IScrollViewer, MicroSugar.Mxui.PlatformView<Gtk.ScrolledWindow>>;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// <see cref="IScrollViewer"/> 的 GTK4 实现：外层 <see cref="ScrolledWindow"/> + 内层 <see cref="Layout"/>。
///
/// <para>
/// 与 GTK3 桥的差别只有三点，其余部分逐条对应：
/// <list type="bullet">
/// <item><b>子视图挂内层的方式</b> —— GTK4 用 <c>SetChild</c>（GTK3 是 <c>Add</c>）；</item>
/// <item><b>内容尺寸的出口</b> —— 本版本里宿主的大小完全由我们自己的 <c>Measure</c> 决定
/// （见 <see cref="Layout.SetContentSize"/>），所以走"自报"；GTK3 那边走 <c>SetSizeRequest</c>；</item>
/// <item><b>事件订阅方式</b> —— GirCore 的信号是 <c>On*</c> 事件（Gtk# 是 <c>*Changed</c>）。</item>
/// </list>
/// </para>
///
/// <para>
/// 与 GTK3 一样，内层沿用框架既有的 <see cref="Layout"/>，于是 Core 子视图的定位路径
/// 一行都不用改 —— 它们的 handler 仍然问"父容器能不能接纳帧"，而父容器就是登记过的
/// <see cref="Layout"/>。
/// </para>
///
/// <para>
/// <b>滚动条四档能表达三档</b>：<c>PolicyType</c> 原生有 <c>Always</c> / <c>Automatic</c> /
/// <c>Never</c>。<see cref="ScrollBarVisibility.Disabled"/> 与
/// <see cref="ScrollBarVisibility.Hidden"/> 同值（<c>Never</c> 只挡条、不挡程序化滚动），
/// "连程序化滚动也不行"那一半由 Core 在 <c>ScrollTo</c> 里拦。
/// </para>
/// </summary>
public class ScrollViewerHandler : ViewHandler<IScrollViewer, PlatformView<ScrolledWindow>>, IScrollViewerHandler, IBackgroundSetter, IClipBoundsSetter
{
    public ScrollViewerHandler() : base(ScrollViewerMapper, ScrollViewerCommandMapper) { }

    /// <summary>最近一次下发的 <see cref="IView.ClipToBounds"/>。初值 <c>null</c> = "还没应用过"。</summary>
    bool? _clipToBounds;

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 GTK4 落地：<c>Gtk.Widget.SetOverflow</c>
    /// （与 <see cref="PanelHandler"/> 同一机制）。
    ///
    /// <para>
    /// 外层是 <c>Gtk.ScrolledWindow</c>（<c>Gtk.Widget</c> 的子类），<c>SetOverflow</c> 对它同样可用：
    /// <c>true</c> = <c>Overflow.Hidden</c>（内容裁在视口内 —— 也就是滚动视口的既成行为）、
    /// <c>false</c> = <c>Overflow.Visible</c>（让内容溢出视口；<b>滚动仍然可用</b>，
    /// 因为滚动由 adjustment 驱动，与裁剪是两个独立旋钮）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>未跑窗口验证</b>（与 <see cref="PanelHandler"/> 的 GTK4 落地同一条限制）：
    /// 依据是"绑定里 <c>SetOverflow</c> 存在 + 官方 enum 原文"，不是真窗口实测。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        if (_clipToBounds == clipToBounds) return;
        _clipToBounds = clipToBounds;
        if (PlatformView?.View is { } scroller)
            scroller.SetOverflow(clipToBounds ? Overflow.Hidden : Overflow.Visible);
    }

    /// <summary>内层内容层。不在 <c>PlatformView</c> 里（它只包外层滚动容器）。</summary>
    Layout? _content;

    Adjustment? _hadjustment;
    Adjustment? _vadjustment;

    /// <summary>最近一次下发的填充（背景画在外层视口，见 <see cref="IBackgroundSetter.SetBackground"/>）。</summary>
    Brush? _background;

    /// <summary>自身尺寸。渐变的角度取决于盒子宽高比，尺寸一变就要重算（见 <c>MapSetFrame</c>）。</summary>
    Size _boxSize;

    /// <summary>上一次真正挂上去的那一段 CSS（内容没变就整段跳过）。</summary>
    string? _appliedCss;

    /// <summary>挂着的那一个 provider。换 CSS 时必须先撤下旧的。</summary>
    CssProvider? _backgroundProvider;

    public static IPropertyMapper<IScrollViewer, IScrollViewerHandler> ScrollViewerMapper =
        new PropertyMapper<IScrollViewer, IScrollViewerHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IView.Width)] = MapSize,
            [nameof(IView.Height)] = MapSize,
            [nameof(IScrollViewer.HorizontalOffset)] = MapHorizontalOffset,
            [nameof(IScrollViewer.VerticalOffset)] = MapVerticalOffset,
            [nameof(IScrollViewer.ExtentWidth)] = MapContentSize,
            [nameof(IScrollViewer.ExtentHeight)] = MapContentSize,
            [nameof(IScrollViewer.HorizontalScrollBarVisibility)] = MapScrollBarVisibility,
            [nameof(IScrollViewer.VerticalScrollBarVisibility)] = MapScrollBarVisibility,
        };

    public static ICommandMapper<IScrollViewer, IScrollViewerHandler> ScrollViewerCommandMapper =
        new CommandMapper<IScrollViewer, IScrollViewerHandler>(ViewHandler.ViewCommandMapper)
        {
            [LayoutCommands.Add] = MapAdd,
            [LayoutCommands.Insert] = MapAdd,
            [LayoutCommands.Remove] = MapRemove,
            [LayoutCommands.Clear] = MapClear,
            [LayoutCommands.SetFrame] = MapSetFrame,
        };

    protected override PlatformView<ScrolledWindow> CreatePlatformElement()
    {
        var scroller = ScrolledWindow.New();

        var content = new Layout();
        scroller.SetChild(content.Widget);
        _content = content;

        return new PlatformView<ScrolledWindow>(
            scroller, scroller.Handle.DangerousGetHandle(), scroller.Dispose);
    }

    protected override void ConnectHandler(IScrollViewer virtualView, PlatformView<ScrolledWindow> platformView)
    {
        if (platformView.View is not { } scroller) return;

        // 两个方向的偏移各订一次 —— GTK 没有"滚动位置变了"这一个事件，
        // 只有 adjustment 的 value-changed。漏一个方向，那个方向就不上报。
        _hadjustment = scroller.GetHadjustment();
        _vadjustment = scroller.GetVadjustment();
        _onAdjusted = Gtk4WeakSignal.For<ScrollViewerHandler, Adjustment>(this, static (handler, sender, args) => handler.OnAdjustmentChanged(sender, args));
        _hadjustment.OnValueChanged += _onAdjusted;
        _vadjustment.OnValueChanged += _onAdjusted;
    }

    protected override void DisconnectHandler(IScrollViewer virtualView, PlatformView<ScrolledWindow> platformView)
    {
        if (_hadjustment is not null) _hadjustment.OnValueChanged -= _onAdjusted!;
        if (_vadjustment is not null) _vadjustment.OnValueChanged -= _onAdjusted!;
        _onAdjusted = null;
        _hadjustment = null;
        _vadjustment = null;

        // 内层刻意不 Dispose（断开后可能重连，而 CreatePlatformElement 只跑一次）；
        // 但它的子控件要摘干净，否则复用到下一个视图时会白得一批子控件。
        _content?.Clear();

        DetachBackgroundProvider();
        _background = null;
        _appliedCss = null;
        _boxSize = default;

        // 裁剪缓存归零：断开后可能重连，装配时那次 SetClipToBounds(true) 会重新写下去
        //（留着上一轮的值会让下一个视图带着上一轮的裁剪设置）。
        _clipToBounds = null;
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 GTK4 落地：给<b>外层</b> <see cref="ScrolledWindow"/>
    /// 挂一段 CSS provider。
    ///
    /// <para>
    /// <b>画哪一层</b>：外层就是滚动容器（视口），背景画在它身上 ⇒ 固定在视口、
    /// <b>不随内容滚动</b>（对齐 WPF，与其余七个桥同一约定）。
    /// 而"怎么画"复用 <see cref="PanelHandler.BuildHostCss"/>，于是支持形态与 <c>Panel</c> 完全一致。
    /// </para>
    ///
    /// <para>
    /// <b>唯一要额外给的是选择器</b>：<see cref="PanelHandler"/> 的宿主是 <c>box</c> 节点，
    /// 而本控件的宿主是 <c>scrolledwindow</c> 节点 —— GTK4 的 CSS 靠节点名命中，
    /// 写错选择器既不生效也不报错（那段教训写在 GTK3 的 <c>BackgroundCssClass</c> 上），
    /// 所以这个参数必须显式传，不能沿用默认值。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        _background = brush;
        ApplyBackgroundCss();
    }

    /// <summary>按当前填充 / 自身尺寸重建 CSS provider。内容与上次相同时整段跳过。</summary>
    void ApplyBackgroundCss()
    {
        if (PlatformView?.View is not { } scroller) return;

        var css = PanelHandler.BuildHostCss(
            _background, Thickness.Zero, null, CornerRadius.Zero, _boxSize, "scrolledwindow");
        if (css == _appliedCss) return;
        _appliedCss = css;

        var styleContext = scroller.GetStyleContext();

        // 先撤下上一次的 provider。css 为 null 时就到此为止 = 不干预（让主题接管）。
        DetachBackgroundProvider();
        if (css is null) return;

        var provider = Gtk.CssProvider.New();
        provider.LoadFromString(css);
        styleContext.AddProvider(provider, (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        _backgroundProvider = provider;
    }

    /// <summary>撤下并释放当前 provider（没有就什么也不做）。</summary>
    void DetachBackgroundProvider()
    {
        if (_backgroundProvider is null) return;
        if (PlatformView?.View is { } scroller) scroller.GetStyleContext().RemoveProvider(_backgroundProvider);
        _backgroundProvider.Dispose();
        _backgroundProvider = null;
    }

    /// <summary>
    /// Adjustment 变化 → <see cref="IScrollViewer.OnScrollOffsetChanged"/>。
    /// 报的是平台 clamp 之后的最终值，桥不夹第二次。
    /// </summary>
    GObject.SignalHandler<Adjustment>? _onAdjusted;

    void OnAdjustmentChanged(Adjustment sender, System.EventArgs args)
    {
        if (VirtualView is not IScrollViewer viewer) return;
        if (PlatformView?.View is not { } scroller) return;

        viewer.OnScrollOffsetChanged(
            Dpi.ToDip(scroller.GetHadjustment().GetValue(), scroller),
            Dpi.ToDip(scroller.GetVadjustment().GetValue(), scroller));
    }

    // —— 映射体 ——

    /// <summary>
    /// 自身尺寸：与其它 GTK 容器一样只排一次重算 —— 位置与尺寸由<b>父容器</b>在分配时落地。
    /// </summary>
    static void MapSize(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
        => viewHandler.PlatformView?.View?.QueueResize();

    static void MapHorizontalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        var adj = scroller.GetHadjustment();
        var value = Dpi.ToGtk(virtualView.HorizontalOffset, scroller);
        if (adj.GetValue() != value) adj.SetValue(value);
    }

    static void MapVerticalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        var adj = scroller.GetVadjustment();
        var value = Dpi.ToGtk(virtualView.VerticalOffset, scroller);
        if (adj.GetValue() != value) adj.SetValue(value);
    }

    /// <summary>
    /// 内容尺寸 → 内层自报的 natural size（本平台"内容尺寸通道"的出口，理由见
    /// <see cref="Layout.SetContentSize"/>）。
    /// </summary>
    static void MapContentSize(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (ContentOf(viewHandler) is not { } content) return;

        content.SetContentSize(
            Dpi.ToGtkSize(virtualView.ExtentWidth, content.Widget),
            Dpi.ToGtkSize(virtualView.ExtentHeight, content.Widget));
    }

    static void MapScrollBarVisibility(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        // GirCore 把 GObject 属性直接映射成 C# 属性（不是 Get/Set 方法对），
        // 所以这里与 GTK3 桥的写法恰好同形。
        scroller.HscrollbarPolicy = ResolvePolicy(virtualView.HorizontalScrollBarVisibility);
        scroller.VscrollbarPolicy = ResolvePolicy(virtualView.VerticalScrollBarVisibility);
    }

    static PolicyType ResolvePolicy(ScrollBarVisibility visibility)
    {
        switch (visibility)
        {
            case ScrollBarVisibility.Visible: return PolicyType.Always;
            case ScrollBarVisibility.Hidden:
            case ScrollBarVisibility.Disabled: return PolicyType.Never;
            default: return PolicyType.Automatic;
        }
    }

    static void MapAdd(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (ContentOf(viewHandler) is not { } content) return;
        if (change.Child.Handler?.PlatformView?.View is not Widget child) return;

        content.Add(child, change.Index);

        // ⚠️ 与 PanelHandler.MapAdd 同一坑：子视图的首个 SetFrame 可能先于这步挂载到达，
        // 被内层 Layout 静默丢掉后早退闸门让它永不重发 ⇒ 内容整体不可见（实测取证见彼处注释）。
        // 清子视图自己的 arrange 有效性，强制重发 —— 与 Android 桥的 RefreshChildFrame 同一修法。
        if (change.Child is IView invalidatable) invalidatable.InvalidateArrange();
    }

    static void MapRemove(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (ContentOf(viewHandler) is not { } content) return;
        if (change.Child.Handler?.PlatformView?.View is not Widget child) return;

        content.Remove(child);
    }

    static void MapClear(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
        => ContentOf(viewHandler)?.Clear();

    static void MapSetFrame(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not Rect frame) return;
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        // 容器自己也是"别人的子视图"，位置由父容器落地（与其它 GTK 控件同一条路）。
        GtkFrameHosts.From(scroller.Parent)?.SetChildFrame(scroller, frame);

        // 记录视口尺寸并让背景重算一次：渐变的角度取决于盒子的宽高比，
        // 纯色与"尺寸未变"的情况都会被 ApplyBackgroundCss 里的缓存整段跳过。
        if (viewHandler is ScrollViewerHandler sc)
        {
            sc._boxSize = new Size(frame.Width, frame.Height);
            sc.ApplyBackgroundCss();
        }

        // 内容尺寸顺手刷一次，与另两个桥同一手法，避免两条通道脱节。
        MapContentSize(viewHandler, virtualView);
    }

    /// <summary>取内层内容层。映射体是静态的，只能从 handler 实例上拿私有字段。</summary>
    static Layout? ContentOf(IScrollViewerHandler viewHandler)
        => viewHandler is ScrollViewerHandler self ? self._content : null;

}
