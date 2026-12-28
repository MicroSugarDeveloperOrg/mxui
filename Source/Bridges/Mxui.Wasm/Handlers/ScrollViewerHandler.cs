using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Media;
using IScrollViewerHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IScrollViewer, MicroSugar.Mxui.PlatformView<System.Runtime.InteropServices.JavaScript.JSObject>>;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// <see cref="IScrollViewer"/> 的 Wasm 实现：<b>双层 div</b>。
///
/// <para>
/// 外层是滚动容器（<c>overflow</c>），内层是内容层（<c>width</c>/<c>height</c> = 内容尺寸），
/// 子视图挂<b>内层</b>。这是本框架第一个"一个 handler 带两个原生视图"的控件 ——
/// <c>PlatformView</c> 只包一个（<c>IViewHandler.PlatformView</c> 是单数），
/// 所以内层只能作为 handler 的<b>私有字段</b>存在。
/// </para>
///
/// <para>
/// <b>「内容尺寸」这条通道在 DOM 上是天然成立的</b>（2026-09-16 无头 Chrome 实测）：
/// <c>scrollHeight</c> 恰好等于内层内容层的高度 —— 内层设 1000px 时 <c>scrollHeight</c>=1000，
/// 改成 2400px 后立刻变成 2400。所以桥只要把内层尺寸设成 Core 给的
/// <see cref="IScrollViewer.ExtentWidth"/> / <see cref="IScrollViewer.ExtentHeight"/>，
/// 滚动范围就自动成立，不需要任何额外的原生调用。
/// </para>
///
/// <para>
/// <b>子视图的坐标系是内容坐标</b>：Core 把子视图 Arrange 到 (0,0) 起始的内容区，
/// 平移由浏览器负责 —— 这正是"用原生滚动容器"换来的东西，本文件一行平移代码都不写。
/// </para>
/// </summary>
public class ScrollViewerHandler : ViewHandler<IScrollViewer, PlatformView<JSObject>>, IScrollViewerHandler, IBackgroundSetter, IClipBoundsSetter
{
    private readonly ViewListeners _listeners = new();

    public ScrollViewerHandler() : base(ScrollViewerMapper, ScrollViewerCommandMapper)
    {
        _onDomScroll = OnDomScroll;
    }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 Wasm 落地：<b>两个方向都是无操作</b>。
    ///
    /// <para>
    /// 外层滚动容器的 <c>overflow</c> <b>已被滚动机制占用</b> —— <c>overflow-x</c>/<c>overflow-y</c>
    /// 同时承担"滚动"与"滚动条可见性"两件事（见本文件的 <c>MapScrollBarVisibility</c>）。
    /// 用 <c>overflow:visible</c> 去表达 <c>false</c> 会把滚动本身一起关掉 ——
    /// 那不是"不裁"，而是"这个控件不再是滚动容器了"。
    /// 所以本桥如实无操作：<c>true</c> 是既成事实（<c>overflow:auto</c> 本来就在裁）。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // 两个方向都无事可做：overflow 被滚动占用，改它等于破坏滚动语义。
    }

    /// <summary>
    /// 内层内容层。<b>不在 <c>PlatformView</c> 里</b>（它只包外层滚动容器），
    /// 所以生命周期由本 handler 自己管 —— 见 <see cref="DisconnectHandler"/> 的说明。
    /// </summary>
    JSObject? _content;

    /// <summary><c>scroll</c> 监听句柄（句柄式 API，<c>Off</c> 时按句柄精确移除）。</summary>
    int _scrollHandle;

    readonly Action _onDomScroll;

    /// <summary>最近一次下发的填充（背景画在外层视口，见 <see cref="IBackgroundSetter.SetBackground"/>）。</summary>
    Brush? _background;

    /// <summary>自身尺寸。渐变的角度取决于盒子宽高比，尺寸一变就要重算（见 <c>MapSetFrame</c>）。</summary>
    Size _boxSize;

    /// <summary>上一次真正写进 DOM 的背景缓存键（内容没变就整段跳过）。</summary>
    string? _appliedBackground;

    public static IPropertyMapper<IScrollViewer, IScrollViewerHandler> ScrollViewerMapper =
        new PropertyMapper<IScrollViewer, IScrollViewerHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IView.Width)] = MapWidth,
            [nameof(IView.Height)] = MapHeight,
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

    protected override PlatformView<JSObject> CreatePlatformElement()
    {
        var scroller = DomApiInterop.CreateElement("div");
        DomApiInterop.SetStyle(scroller, "position", "absolute");
        DomApiInterop.SetStyle(scroller, "overflow", "auto");
        DomApiInterop.SetStyle(scroller, "box-sizing", "border-box");

        // 内层：绝对定位在内容区原点。
        // ⚠️ 用 absolute 而不是默认流内布局：Core 的子视图本身就是 absolute
        // （见 PanelHandler 的说明），混用两套定位模型会让子视图的 left/top 失去参照。
        // 实测确认 absolute 的内层仍然参与 scrollHeight 计算（内层 1000px → scrollHeight 1000）。
        var content = DomApiInterop.CreateElement("div");
        DomApiInterop.SetStyle(content, "position", "absolute");
        DomApiInterop.SetStyle(content, "left", "0px");
        DomApiInterop.SetStyle(content, "top", "0px");
        DomApiInterop.AppendChild(scroller, content);
        _content = content;

        return new PlatformView<JSObject>(scroller, nint.Zero, scroller.Dispose);
    }

    protected override void ConnectHandler(IScrollViewer virtualView, PlatformView<JSObject> platformView)
    {
        if (platformView.View is { } scroller)
            _scrollHandle = _listeners.On(scroller, "scroll", _onDomScroll);
    }

    protected override void DisconnectHandler(IScrollViewer virtualView, PlatformView<JSObject> platformView)
    {
        if (_scrollHandle != 0)
        {
            _listeners.Off(_scrollHandle);
            _scrollHandle = 0;
        }

        // 内层<b>刻意不 Dispose</b>：断开后可能还会重连，而 CreatePlatformElement 只跑一次，
        // 重连时不会再建内层 —— 销毁它等于把内容弄丢。
        // DOM 节点的回收由 JS GC 负责（JSObject.Dispose 只是释放这一侧的引用句柄），
        // 与 PanelHandler 断开时只 ClearChildren、不销毁子视图同一手法。
        _content = null;

        _background = null;
        _appliedBackground = null;
        _boxSize = default;
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 Wasm 落地：写<b>外层滚动 div</b> 的 <c>background-*</c> 内联样式。
    ///
    /// <para>
    /// <b>画哪一层</b>：外层是滚动容器（<c>overflow</c>），背景画在它身上 ⇒ 固定在视口、
    /// <b>不随内容滚动</b>（对齐 WPF，与其余七个桥同一约定）。
    /// 而"怎么画"复用 <see cref="BackgroundStyles.Resolve"/>，于是支持形态与 <c>Panel</c> 完全一致。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        _background = brush;
        ApplyBackground();
    }

    /// <summary>
    /// 按当前填充 / 自身尺寸重新生成内联样式并写进 DOM。内容与上次相同时整段跳过。
    /// </summary>
    void ApplyBackground()
    {
        if (PlatformView?.View is not { } div) return;

        // 五条都要写：CSS 里 background-* 各条是<b>独立</b>属性，只改其中几条会让
        // 上一次留下的其余几条继续生效（理由与 PanelHandler 同名方法一致）。
        var background = BackgroundStyles.Resolve(_background, _boxSize);

        if (background.CacheKey == _appliedBackground) return;
        _appliedBackground = background.CacheKey;

        DomApiInterop.SetStyle(div, "background-image", background.Image);
        DomApiInterop.SetBackgroundColor(div, background.Color);
        DomApiInterop.SetStyle(div, "background-size", background.Size);
        DomApiInterop.SetStyle(div, "background-position", background.Position);
        DomApiInterop.SetStyle(div, "background-repeat", background.Repeat);
    }

    /// <summary>
    /// 原生 scroll 事件 → <see cref="IScrollViewer.OnScrollOffsetChanged"/>（平台 → 虚拟的既定上报模式）。
    ///
    /// <para>
    /// 回调无参（<c>DomApiInterop.On</c> 的形状），所以偏移要自己读回来。
    /// <b>读到的就是平台 clamp 之后的最终值</b>（实测：设 99999 读到 915），
    /// 原样上报，由 Core 接受 —— 不要在桥里夹一次，否则两侧模型会分叉。
    /// </para>
    /// </summary>
    void OnDomScroll()
    {
        if (VirtualView is not IScrollViewer viewer) return;
        if (PlatformView?.View is not { } scroller) return;

        viewer.OnScrollOffsetChanged(
            ReadNumber(scroller, "scrollLeft"),
            ReadNumber(scroller, "scrollTop"));
    }

    // —— 映射体 ——

    static void MapWidth(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        SetStylePx(scroller, "width", virtualView.Width);
    }

    static void MapHeight(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        SetStylePx(scroller, "height", virtualView.Height);
    }

    static void MapHorizontalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        WriteNumber(scroller, "scrollLeft", virtualView.HorizontalOffset);
    }

    static void MapVerticalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        WriteNumber(scroller, "scrollTop", virtualView.VerticalOffset);
    }

    /// <summary>
    /// 内容尺寸 → 内层 div 的宽高。DOM 的 <c>scrollHeight</c> / <c>scrollWidth</c> 由此撑出（实测确证）。
    /// </summary>
    static void MapContentSize(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (ContentOf(viewHandler) is not { } content) return;
        SetStylePx(content, "width", virtualView.ExtentWidth);
        SetStylePx(content, "height", virtualView.ExtentHeight);

        ReportViewport(viewHandler);
    }

    /// <summary>
    /// 把外层 div 的<b>有效视口</b>报给 Core（见 <see cref="IScrollViewer.OnViewportChanged"/>）。
    ///
    /// <para>
    /// <b>为什么要报</b>：<c>overflow:auto</c> 的滚动条是<b>占位式</b>的（与 WinForms / GTK3 同类），
    /// 一出就把 <c>clientWidth</c>/<c>clientHeight</c> 各吃掉十几像素 —— 本桥 2026-09-16 实测过
    /// （容器 200×100 + 内容 500×1000 ⇒ client 185×85），当时记的结论是"不做视口回写"；
    /// 2026-10-01 在 WinForms 上它被证明会<b>级联出第二条滚动条</b>（Core 报可滚量 0、画面却有纵向条），
    /// 于是这条通道补上（GTK3 桥同一处置）。
    /// </para>
    ///
    /// <para>
    /// <b>读的时机</b>：紧跟在"写内容尺寸"之后 —— 读 <c>clientWidth</c>/<c>clientHeight</c>
    /// 会强制一次回流，所以拿到的是"刚决定完要不要滚动条"之后的值，不是上一趟的。
    /// ⚠️ 已知缺口：内容尺寸没变、而滚动条因别的原因出现/消失时不会重读
    ///（窗口缩放会走本方法，那条路是通的）。
    /// </para>
    /// </summary>
    static void ReportViewport(IScrollViewerHandler viewHandler)
    {
        if (viewHandler is not ScrollViewerHandler self) return;
        if (self.VirtualView is not IScrollViewer viewer) return;
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        viewer.OnViewportChanged(
            ReadNumber(scroller, "clientWidth"),
            ReadNumber(scroller, "clientHeight"));
    }

    /// <summary>
    /// 滚动条策略 → <c>overflow-x</c> / <c>overflow-y</c>。
    ///
    /// <para>
    /// ⚠️ 必须分方向写，不能用 <c>overflow</c> 简写：简写会同时覆盖两个方向，
    /// 于是"横向隐藏、纵向自动"这种组合永远设不出来。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <see cref="ScrollBarVisibility.Disabled"/> 与 <see cref="ScrollBarVisibility.Hidden"/>
    /// 在 DOM 上落到同一个值 —— <c>overflow:hidden</c> <b>只挡用户手势，不挡脚本赋值</b>
    /// （实测：设 <c>scrollTop = 400</c> 生效）。"连程序化滚动也不行"那一半由 Core 在
    /// <c>ScrollTo</c> 里拦住，本桥做不到也不该做。
    /// </para>
    /// </summary>
    static void MapScrollBarVisibility(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        SetStyleIfChanged(scroller, "overflow-x", ResolveOverflow(virtualView.HorizontalScrollBarVisibility));
        SetStyleIfChanged(scroller, "overflow-y", ResolveOverflow(virtualView.VerticalScrollBarVisibility));
    }

    static string ResolveOverflow(ScrollBarVisibility visibility)
    {
        switch (visibility)
        {
            case ScrollBarVisibility.Visible: return "scroll";
            case ScrollBarVisibility.Hidden:
            case ScrollBarVisibility.Disabled: return "hidden";
            default: return "auto";
        }
    }

    static void MapAdd(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (ContentOf(viewHandler) is not { } content) return;
        if (change.Child.Handler?.PlatformView?.View is not JSObject child) return;

        // 子视图挂内层 —— 这一行是"双层宿主"的全部意义所在。
        if (change.Index < 0)
        {
            DomApiInterop.AppendChild(content, child);
            return;
        }

        JSObject? reference = null;
        var siblings = virtualView.Children;
        if (change.Index < siblings.Count - 1
            && siblings[change.Index + 1].Handler?.PlatformView?.View is JSObject next)
        {
            reference = next;
        }

        DomApiInterop.InsertBefore(content, child, reference);
    }

    static void MapRemove(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (ContentOf(viewHandler) is not { } content) return;
        if (change.Child.Handler?.PlatformView?.View is not JSObject child) return;

        DomApiInterop.RemoveChild(content, child);
    }

    static void MapClear(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (ContentOf(viewHandler) is not { } content) return;
        DomApiInterop.ClearChildren(content);
    }

    static void MapSetFrame(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        // 外层：位置与视口尺寸（与其它容器同形）
        SetStylePx(scroller, "left", rect.X);
        SetStylePx(scroller, "top", rect.Y);
        SetStylePx(scroller, "width", rect.Width);
        SetStylePx(scroller, "height", rect.Height);

        // 内层：内容尺寸。布局一趟就会变一次，所以这里一并刷 ——
        // 单靠 Extent 的映射键也够，但 SetFrame 已经在这里了，顺手保证两者不会脱节。
        if (ContentOf(viewHandler) is { } content)
        {
            SetStylePx(content, "width", virtualView.ExtentWidth);
            SetStylePx(content, "height", virtualView.ExtentHeight);
        }

        // 记录视口尺寸并让背景重算一次：渐变的角度取决于盒子的宽高比，
        // 纯色与"尺寸未变"的情况都会被 ApplyBackground 里的缓存整段跳过。
        if (viewHandler is ScrollViewerHandler sc)
        {
            sc._boxSize = new Size(rect.Width, rect.Height);
            sc.ApplyBackground();
        }
    }

    // —— 小工具 ——

    /// <summary>取内层内容层。映射体是静态的，只能从 handler 实例上拿私有字段。</summary>
    static JSObject? ContentOf(IScrollViewerHandler viewHandler)
        => viewHandler is ScrollViewerHandler self ? self._content : null;

    static void SetStylePx(JSObject element, string property, double value)
        => SetStyleIfChanged(element, property, value.ToString(CultureInfo.InvariantCulture) + "px");

    static void SetStyleIfChanged(JSObject element, string property, string value)
    {
        if (DomApiInterop.GetStyle(element, property) != value)
            DomApiInterop.SetStyle(element, property, value);
    }

    /// <summary>
    /// 读一个数值属性。<c>DomApiInterop.GetProperty</c> 一律返回字符串，
    /// 且元素缺失 / 值为 null 时给<b>空串</b> —— 解析失败必须降级为 0（本框架契约：绝不抛）。
    /// </summary>
    static double ReadNumber(JSObject element, string property)
    {
        var raw = DomApiInterop.GetProperty(element, property);
        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0d;
    }

    /// <summary>
    /// 写一个数值属性。<b>必须走 <see cref="CultureInfo.InvariantCulture"/></b> ——
    /// 在小数点是逗号的区域设出 <c>"300,5"</c>，<c>el.scrollTop = "300,5"</c> 会静默变成 0，
    /// 症状是"程序化滚动在某些机器上失效"。
    /// </summary>
    static void WriteNumber(JSObject element, string property, double value)
    {
        var text = value.ToString(CultureInfo.InvariantCulture);
        if (ReadNumber(element, property).ToString(CultureInfo.InvariantCulture) == text) return;
        DomApiInterop.SetProperty(element, property, text);
    }
}
