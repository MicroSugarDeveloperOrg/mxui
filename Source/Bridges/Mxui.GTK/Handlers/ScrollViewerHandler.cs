using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Media;
using IScrollViewerHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IScrollViewer, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Native.Gtk.ScrolledWindow>>;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// <see cref="IScrollViewer"/> 的 GTK3 实现：外层 <see cref="ScrolledWindow"/> + 内层 <see cref="Layout"/>。
///
/// <para>
/// 内层沿用框架既有的 <see cref="Layout"/>（Core 的 Panel / StackPanel / Grid 在本平台的唯一宿主），
/// 于是 Core 子视图的定位路径<b>一行都不用改</b>：它们的 handler 仍然问
/// "我的父容器能不能接纳帧"，而父容器恰好就是登记过的 <see cref="Layout"/>。
/// 这是本框架"能力查询而非类型嗅探"的既有约定带来的直接好处。
/// </para>
///
/// <para>
/// <b>「内容尺寸」这条通道走 <c>SetSizeRequest</c>（2026-09-16 实测定论）</b>：
/// 内层宿主是一个"没有自然尺寸"的容器（它只管摆子控件，从不自报大小），
/// 光靠它撑不出滚动范围 —— 实测阴性对照：不设尺寸请求时 <c>vadj.upper</c> 停在 300（= 视口高）、
/// 三档偏移像素完全不变；设了 <c>set_size_request(400, 1200)</c> 之后 <c>upper</c> 变成 1200，
/// 像素红 → 绿 → 蓝依次出现。所以内容尺寸必须由桥显式写进去。
/// </para>
///
/// <para>
/// <b>滚动条四档能表达三档</b>：<c>PolicyType</c> 原生就有 <c>Always</c> / <c>Automatic</c> /
/// <c>Never</c>，是八个平台里少数能直接对上 <see cref="ScrollBarVisibility"/> 的。
/// 剩下的 <see cref="ScrollBarVisibility.Disabled"/> 与 <see cref="ScrollBarVisibility.Hidden"/>
/// 在 GTK 上落到同一个值（<c>Never</c> 只挡条、不挡程序化滚动）——
/// "连程序化滚动也不行"那一半由 Core 在 <c>ScrollTo</c> 里拦，与 Wasm 桥同一手法。
/// </para>
///
/// <para>
/// ★★ <b>"页面整片透明"—— Viewport 那一层必须跟着上色（2026-09-30 实机踩到）</b>。
///
/// <para>
/// <b>症状</b>：把一个 <see cref="ScrolledWindow"/> 放在页面根部（移动端最常见的"整页滚动"）
/// 之后，客户区**整片透出别的应用的像素** —— 实测截图里能直接看到后面控制台窗口的
/// <c>Skipped loading symbols…</c> 文本；缩放窗口后画面还会停在旧内容上。
/// </para>
///
/// <para>
/// <b>根因（进程内控件链实测）</b>：GTK 会为"<b>不实现 <c>GtkScrollable</c> 的子控件</b>"
/// 自动插入一个 <c>Viewport</c>，于是实际链条是
/// <c>Window → Layout → ScrolledWindow → Viewport → Layout(内容)</c>；
/// 而 <c>Viewport</c> <b>自带原生表面</b>（实测 <c>hasWindow=True</c>）、
/// 有效背景 <b><c>alpha=0</c> 全透明</b> ⇒ 它把 ScrolledWindow 自己那块背景整块盖住。
/// 外层原本画到的那块白底（<c>Window.Background</c>）也就到不了它下面。
/// </para>
///
/// <para>
/// <b>为什么以前没暴露</b>：内容原来直接挂在窗口上，而自研 <see cref="Layout"/> 是
/// <b>无表面</b>（<c>hasWindow=False</c>）控件，它画在**窗口**的表面上 ⇒ 窗口背景自然透出。
/// 中间插进来的 Viewport 改变了"谁有表面"，于是透出关系断了。
/// </para>
///
/// <para>
/// <b>修法</b>：给 Viewport 也挂上同一个背景类（见 <c>ApplyBackgroundCss</c> 的注释）。
/// 语义上也正好对：Viewport 的表面<b>不随内容滚动</b>，正是"背景固定在视口"那条约定要的那一层。
/// ⚠️ 只给 ScrolledWindow 上色**实测无效** —— 改前/改后截图逐字节相同，别重复走那条路。
/// </para>
/// </para>
/// </summary>
public class ScrollViewerHandler : ViewHandler<IScrollViewer, PlatformView<Native.Gtk.ScrolledWindow>>, IScrollViewerHandler, IBackgroundSetter, IClipBoundsSetter
{
    public ScrollViewerHandler() : base(ScrollViewerMapper, ScrollViewerCommandMapper) { }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 GTK3 落地：<b>两个方向都是无操作</b>。
    ///
    /// <para>
    /// 外层是 <c>Gtk.ScrolledWindow</c> —— 它<b>本来就裁</b>（滚动视口的内容必须裁在视口内，
    /// 否则谈不上滚动），所以 <c>true</c> 是既成事实。而 <c>false</c> 在本仓
    /// <b>没有已验证路径</b>：<see cref="PanelHandler"/> 的注释里记了两条实测死路
    /// （<c>SetClip(自己∪子元素)</c> 会让子控件零次 draw、自研容器自带 <c>GdkWindow</c> 会 abort 整个进程），
    /// 不在滚动容器上重走一遍。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // 两个方向都无事可做：true 是 ScrolledWindow 的既成行为，false 无已验证路径。
    }

    /// <summary>内层内容层。不在 <c>PlatformView</c> 里（它只包外层滚动容器）。</summary>
    Layout? _content;
    ScrollViewport? _viewport;
    double _contentScale;

    // 偏移变化的原生回调挂在 Adjustment 上，断开时要按原引用摘掉。

    /// <summary>最近一次下发的填充（背景画在外层视口，见 <see cref="IBackgroundSetter.SetBackground"/>）。</summary>
    Brush? _background;

    /// <summary>自身尺寸。渐变的角度取决于盒子宽高比，尺寸一变就要重算（见 <c>MapSetFrame</c>）。</summary>
    Size _boxSize;

    /// <summary>上一次真正挂上去的那一段 CSS（内容没变就整段跳过）。</summary>
    string? _appliedCss;

    /// <summary>挂着的那一个 provider。换 CSS 时必须先撤下旧的。</summary>
    Native.CssProvider? _backgroundProvider;

    /// <summary>
    /// 内层 <c>Viewport</c> 那一份 provider（见 <c>ApplyBackgroundCss</c> 的说明）。
    /// 单独一个实例而不是共用 <see cref="_backgroundProvider"/>：撤下时必须两个 context 对称摘掉，
    /// 共用实例会让"摘一个"变成"两边都没了"的隐患。
    /// </summary>
    Native.CssProvider? _viewportProvider;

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

    protected override PlatformView<Native.Gtk.ScrolledWindow> CreatePlatformElement()
    {
        Native.GtkThread.Initialize();
        var scroller = new Native.Gtk.ScrolledWindow();

        var content = new Layout();
        var viewport = new ScrollViewport();
        Native.Abi.gtk_container_add(viewport.Handle, content.Handle);
        Native.Abi.gtk_container_add(scroller.Handle, viewport.Handle);
        _content = content;
        _viewport = viewport;

        return new GtkPlatformView<Native.Gtk.ScrolledWindow>(scroller);
    }

    protected override void ConnectHandler(IScrollViewer virtualView, PlatformView<Native.Gtk.ScrolledWindow> platformView)
    {
        var weak = new WeakReference<ScrollViewerHandler>(this);
        platformView.View?.Observe(
            () => { if (weak.TryGetTarget(out var handler)) handler.OnSizeAllocated(); },
            () => { if (weak.TryGetTarget(out var handler)) handler.OnMapped(); },
            () => { if (weak.TryGetTarget(out var handler)) handler.OnAdjustmentChanged(); }, GtkPeers.Report);
    }

    protected override void DisconnectHandler(IScrollViewer virtualView, PlatformView<Native.Gtk.ScrolledWindow> platformView)
    {
        platformView.View?.StopObserving();

        if (_content is not null && _content.LiveHandle != IntPtr.Zero)
        {
            Native.Gtk.ContainerChildren.RemoveExcept(_content.Handle);
        }

        DetachBackgroundProvider();
        _background = null;
        _appliedCss = null;
        _boxSize = default;
        _contentScale = 0;
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 GTK3 落地：给<b>外层</b> <see cref="ScrolledWindow"/>
    /// 挂一段 CSS provider。
    ///
    /// <para>
    /// <b>画哪一层</b>：外层就是滚动容器（视口），背景画在它身上 ⇒ 固定在视口、
    /// <b>不随内容滚动</b>（对齐 WPF，与其余七个桥同一约定）。
    /// 而"怎么画"复用 <see cref="PanelHandler.BuildHostCss"/>（纯色 / 线性渐变 / 径向渐变 /
    /// 贴图全支持），于是支持形态与 <c>Panel</c> 完全一致 —— 这里只传"无边框"的三件套。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="PanelHandler"/> 唯一的差别</b>：那边还要拨 <c>PaintsAppearance</c>
    /// （自定义 <see cref="Layout"/> 自绘背景与边框的开关）。<see cref="ScrolledWindow"/> 是原生控件，
    /// 背景由 GTK 自己的样式系统画，没有那个开关。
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
        if (((ViewHandler)this).PlatformView?.View is not ScrolledWindow scroller) return;

        // ★★ 类必须同时挂在**外层滚动控件**与**内层 Viewport** 上（2026-09-30 实机踩到，
        // 症状与取证见类型注释里的"页面整片透明"一节）：
        // GTK 会为"不实现 <c>GtkScrollable</c> 的子控件"自动插入一个 <c>Viewport</c>，
        // 而 **Viewport 自带原生表面**（实测 <c>hasWindow=True</c>）、默认背景是
        // <b><c>alpha=0</c> 全透明</b> ⇒ 它把 ScrolledWindow 自己画的那块背景**整块盖住**。
        // 只给 ScrolledWindow 上色**实测无效**（改前/改后截图逐字节相同），所以这一层必须补上。
        //
        // 显式持有 Viewport，避免 GTK 自动创建的表面在重新挂载时丢失背景。
        // 未指定 Background 时，由 ScrollViewport 重绘祖先背景，而非硬编码白色。
        var viewport = _viewport;
        EnsureBackgroundClass(scroller);
        if (viewport is not null) EnsureBackgroundClass(viewport);

        var css = PanelHandler.BuildHostCss(
            _background, Thickness.Zero, null, CornerRadius.Zero, _boxSize);
        if (css == _appliedCss) return;
        _appliedCss = css;

        // 先撤下上一次的 provider。css 为 null 时就到此为止 = 不干预（让主题接管）。
        DetachBackgroundProvider();
        if (css is null)
        {
            Native.Abi.gtk_widget_queue_draw(scroller.Handle);
            if (viewport is not null) Native.Abi.gtk_widget_queue_draw(viewport.Handle);
            return;
        }

        var provider = new Native.CssProvider();
        provider.LoadFromData(css);
        Native.StyleContext.Get(scroller.Handle).AddProvider(provider, StyleProviderPriority.Application);
        _backgroundProvider = provider;

        // ★ 内层 Viewport 另挂一份：实测"类挂上了、有效背景仍是 alpha=0" —— provider 挂在
        // **外层** context 上时，内层那个独立表面读不到它（见类型注释的"页面整片透明"一节）。
        // 这一层必须自己拿一份 provider，规则才真的在那层落地。
        if (viewport is not null)
        {
            var viewportProvider = new Native.CssProvider();
            viewportProvider.LoadFromData(css);
            Native.StyleContext.Get(viewport.Handle).AddProvider(viewportProvider, StyleProviderPriority.Application);
            _viewportProvider = viewportProvider;
        }

        // AddProvider 未必让重绘同步落到本帧上，而"背景变了、尺寸没变"最容易漏 —— 显式排一次。
        Native.Abi.gtk_widget_queue_draw(scroller.Handle);
        if (viewport is not null) Native.Abi.gtk_widget_queue_draw(viewport.Handle);
    }

    /// <summary>把背景类挂到某个控件的 style context 上（已经在上面就什么都不做）。</summary>
    static void EnsureBackgroundClass(Widget widget)
    {
        var style = Native.StyleContext.Get(widget.Handle);
        if (!style.HasClass(PanelHandler.BackgroundCssClass))
            style.AddClass(PanelHandler.BackgroundCssClass);
    }

    /// <summary>撤下并释放当前 provider（两个 context 各摘各的；没有就什么也不做）。</summary>
    void DetachBackgroundProvider()
    {
        var background = _backgroundProvider;
        var viewport = _viewportProvider;
        _backgroundProvider = null;
        _viewportProvider = null;
        background?.Dispose();
        viewport?.Dispose();
    }

    /// <summary>
    /// Adjustment 变化 → <see cref="IScrollViewer.OnScrollOffsetChanged"/>。
    /// 报的是平台 clamp 之后的最终值（<c>Value</c> 读到什么就报什么），桥不夹第二次。
    /// </summary>
    void OnAdjustmentChanged()
    {
        if (((ViewHandler)this).VirtualView is not IScrollViewer viewer) return;
        var view = ((IScrollViewerHandler)this).PlatformView;
        if (view?.View is not { } scroller) return;
        var factor = Dpi.FactorOf(view.Peer<ScrolledWindow>());
        viewer.OnScrollOffsetChanged(scroller.Horizontal / factor, scroller.Vertical / factor);
    }

    void OnSizeAllocated()
    {
        if (((ViewHandler)this).VirtualView is not IScrollViewer viewer ||
            ((ViewHandler)this).PlatformView?.View is not ScrolledWindow scroller) return;
        // A monitor change may keep the DIP extent unchanged. GTK still needs
        // a new pixel request; Layout's child-frame path already does the same.
        if (Math.Abs(_contentScale - Dpi.FactorOf(scroller)) >= 0.001) MapContentSize(this, viewer);
    }

    void OnMapped()
    {
        if (((ViewHandler)this).VirtualView is not IScrollViewer viewer) return;
        MapContentSize(this, viewer);
        ApplyBackgroundCss();
        if (_viewport is { } port) Native.Abi.gtk_widget_queue_draw(port.Handle);
    }

    // —— 映射体 ——

    /// <summary>
    /// 自身尺寸：与其它 GTK 容器一样只排一次重算 —— 位置与尺寸都由<b>父容器</b>在
    /// 分配时落地（见 <see cref="IGtkFrameHost"/> 的说明），这里插不上手。
    /// </summary>
    static void MapSize(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
        { if (viewHandler.PlatformView?.View is { } host) Native.Abi.gtk_widget_queue_resize(host.Handle); }

    static void MapHorizontalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        scroller.Horizontal = virtualView.HorizontalOffset * Dpi.FactorOf(viewHandler.PlatformView.Peer<ScrolledWindow>());
    }

    static void MapVerticalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        scroller.Vertical = virtualView.VerticalOffset * Dpi.FactorOf(viewHandler.PlatformView.Peer<ScrolledWindow>());
    }

    /// <summary>
    /// 内容尺寸 → 内层的尺寸请求。这是本平台"内容尺寸通道"的唯一入口（理由见类型注释里的实测）。
    /// </summary>
    static void MapContentSize(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (ContentOf(viewHandler) is not { } content) return;

        var factor = Dpi.FactorOf(content);
        Native.Abi.gtk_widget_set_size_request(content.Handle,
            ContentExtentToPixel(virtualView.ExtentWidth, factor),
            ContentExtentToPixel(virtualView.ExtentHeight, factor));
        if (viewHandler is ScrollViewerHandler self) self._contentScale = factor;
    }

    /// <summary>
    /// 滚动条策略 → <c>PolicyType</c>。四档里 <c>Disabled</c> 与 <c>Hidden</c> 同值（<c>Never</c>），
    /// 差别只在 Core 侧拦不拦程序化滚动。
    /// </summary>
    static void MapScrollBarVisibility(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        scroller.SetPolicy((int)ResolvePolicy(virtualView.HorizontalScrollBarVisibility),
            (int)ResolvePolicy(virtualView.VerticalScrollBarVisibility));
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

        Native.Abi.gtk_container_add(content.Handle, child.Handle);
        if (change.Index >= 0) content.MoveChildTo(child, change.Index);

        // ⚠️ 与 PanelHandler.MapAdd 同一坑：子视图的首个 SetFrame 可能先于这步挂载到达，
        // 被静默丢掉后早退闸门让它永不重发 ⇒ 内容整体不可见。清子视图自己的 arrange
        // 有效性强制重发 —— 与 Android / GTK4 桥的同一修法。
        if (change.Child is IView invalidatable) invalidatable.InvalidateArrange();
    }

    static void MapRemove(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (ContentOf(viewHandler) is not { } content) return;
        if (change.Child.Handler?.PlatformView?.View is not Widget child) return;

        Native.Abi.gtk_container_remove(content.Handle, child.Handle);
    }

    static void MapClear(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (ContentOf(viewHandler) is not { } content) return;
        Native.Gtk.ContainerChildren.RemoveExcept(content.Handle);
    }

    static void MapSetFrame(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not Rect frame) return;
        if (viewHandler.PlatformView.Peer<ScrolledWindow>() is not { } scroller) return;

        // 容器自己也是"别人的子视图"，位置由父容器落地（与其它 GTK 控件同一条路）。
        GtkFrameHosts.From(GtkPeers.Parent(scroller))?.SetChildFrame(scroller, frame);

        // 记录视口尺寸并让背景重算一次：渐变的角度取决于盒子的宽高比，
        // 纯色与"尺寸未变"的情况都会被 ApplyBackgroundCss 里的缓存整段跳过。
        if (viewHandler is ScrollViewerHandler sc)
        {
            sc._boxSize = new Size(frame.Width, frame.Height);
            sc.ApplyBackgroundCss();
        }

        // 内容尺寸顺手刷一次，与 Wasm / WinForms 桥同一手法，避免两条通道脱节。
        MapContentSize(viewHandler, virtualView);
    }

    /// <summary>取内层内容层。映射体是静态的，只能从 handler 实例上拿私有字段。</summary>
    static Layout? ContentOf(IScrollViewerHandler viewHandler)
        => viewHandler is ScrollViewerHandler self ? self._content : null;

    /// <summary>
    /// 逻辑值 → 像素。与 <see cref="Layout"/> 的 <c>ToPixel</c> 同一条规则：
    /// 退化值（NaN / 极小）给 1，极大值钳到 <c>int.MaxValue</c>。
    /// </summary>
    internal static int ContentExtentToPixel(double value, double factor)
    {
        var pixels = value * factor;
        return double.IsNaN(pixels) || pixels <= 1 ? 1
            : pixels >= int.MaxValue ? int.MaxValue : (int)Math.Ceiling(pixels);
    }
}
