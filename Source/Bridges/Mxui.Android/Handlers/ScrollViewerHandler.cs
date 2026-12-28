using AView = Android.Views.View;
using AViewGroup = Android.Views.ViewGroup;
using Android.Content;
using Android.Views;
using Android.Widget;
using AndroidX.Core.Widget;
using MicroSugar.Mxui.Media;
using IScrollViewerHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IScrollViewer, MicroSugar.Mxui.PlatformView<AndroidX.Core.Widget.NestedScrollView>>;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// <see cref="IScrollViewer"/> 的 Android 实现：<c>ScrollView</c> → <c>HorizontalScrollView</c> → 内容层。
///
/// <para>
/// <b>为什么这里是三层而不是两层</b>（本平台独有的结构约束）：
/// Android 的 <c>ScrollView</c> <b>只管纵向</b>、<c>HorizontalScrollView</c> <b>只管横向</b> ——
/// 没有任何一个原生控件同时支持两个方向（这与其余七个平台都不同）。要让两个方向的偏移都成立，只能嵌套。
/// 纵向层用 <see cref="NestedScrollView"/>（而非框架 <c>ScrollView</c>）：前者实现了
/// <c>NestedScrollingParent</c>，内层纵向滚动器才能和外层协商（内层优先、到边界再交外层），
/// 否则纵向-纵向嵌套会被外层整页 <c>ScrollView</c> 一把抢走手势。
/// 分工是：外层 <see cref="NestedScrollView"/> 出纵向偏移、中层 <c>HorizontalScrollView</c> 出横向偏移、
/// 最内层 <c>FrameLayout</c> 承载 Core 的子视图。
/// </para>
///
/// <para>
/// <b>惰性轴不可拦截</b>：某轴 <c>Disabled</c> 时，对应原生层必须变成"穿透"——
/// 否则一个禁用横向的祖先 <c>HorizontalScrollView</c> 仍会拦走横向手势、却因无横向范围而把它静默吞掉
/// （详见 <see cref="MxuiHorizontalScrollView.Scrollable"/>）。这是 ②/③-轮播这类"横向条嵌在纵向整页里"能滑动的前提。
/// </para>
///
/// <para>
/// 内层沿用 <c>FrameLayout</c>（与 <see cref="PanelHandler"/> 同型），于是子视图的定位路径
/// 一行都不用改 —— 它们仍然走 <c>MxuiPlatformCommands</c> 的 margin 定位。
/// </para>
///
/// <para>
/// <b>偏移单位是物理像素</b>：<c>ScrollX</c> / <c>ScrollY</c> 都是 px，
/// 进出都要过 <see cref="Dpi"/>（桥内唯一的密度出口）。
/// </para>
///
/// <para>
/// <b>滚动条只有两档</b>：Android 只有 <c>VerticalScrollBarEnabled</c> /
/// <c>HorizontalScrollBarEnabled</c> 两个布尔开关，
/// <see cref="ScrollBarVisibility.Hidden"/> 与 <see cref="ScrollBarVisibility.Disabled"/>
/// 落到同一个值，<see cref="ScrollBarVisibility.Visible"/> 与
/// <see cref="ScrollBarVisibility.Auto"/> 也落到同一个值（条由平台按需显示）。
/// "连程序化滚动也不行"那一半由 Core 在 <c>ScrollTo</c> 里拦。
/// </para>
/// </summary>
public class ScrollViewerHandler : ViewHandler<IScrollViewer, PlatformView<NestedScrollView>>, IScrollViewerHandler, IBackgroundSetter, IClipBoundsSetter
{
    public ScrollViewerHandler() : base(ScrollViewerMapper, ScrollViewerCommandMapper) { }

    /// <summary>最近一次下发的 <see cref="IView.ClipToBounds"/>。初值 <c>null</c> = "还没应用过"。</summary>
    bool? _clipToBounds;

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 Android 落地：<c>ViewGroup.SetClipChildren</c>
    /// （与 <see cref="PanelHandler"/> 同一机制）。外层 <c>NestedScrollView</c> 是 <c>FrameLayout</c> 的子类，
    /// 裁剪由 <c>ClipChildren</c> 控制，与滚动（<c>ScrollY</c>）是两个独立旋钮。
    /// <c>true</c> = 无操作（默认就是裁）、<c>false</c> = <c>SetClipChildren(false)</c>。
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        if (_clipToBounds == clipToBounds) return;
        _clipToBounds = clipToBounds;
        if (PlatformView?.View is { } container) container.SetClipChildren(clipToBounds);
    }

    /// <summary>中层横向滚动控件（纵向由 <c>PlatformView</c> 里的 NestedScrollView 承担）。</summary>
    MxuiHorizontalScrollView? _hsv;

    /// <summary>内层内容层。不在 <c>PlatformView</c> 里（它只包外层 ScrollView）。</summary>
    FrameLayout? _content;

    /// <summary>
    /// 背景填充器 —— 与 <see cref="PanelHandler"/> 共用同一份实现
    /// （"抽"而不是"复制"，理由见 <see cref="BackgroundPainter"/> 的注释）。
    /// </summary>
    readonly BackgroundPainter _painter = new();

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

    /// <summary>
    /// 命令映射以 <see cref="MxuiPlatformCommands.Default"/> 为上游 —— 于是"把布局结果
    /// 落到原生视图"这件事仍然只有平台那一处实现（<c>SetFrame</c> 不在这里重写）。
    /// 内容尺寸也不挂在 <c>SetFrame</c> 上：它走属性通道（Core 在测量出新的 Extent 时
    /// 会显式 <c>UpdateValue</c>），与"尺寸变化才通知"的语义正好对上。
    /// </summary>
    public static ICommandMapper<IScrollViewer, IScrollViewerHandler> ScrollViewerCommandMapper =
        new CommandMapper<IScrollViewer, IScrollViewerHandler>(MxuiPlatformCommands.Default)
        {
            [LayoutCommands.Add] = MapAdd,
            [LayoutCommands.Insert] = MapAdd,
            [LayoutCommands.Remove] = MapRemove,
            [LayoutCommands.Clear] = MapClear,
        };

    protected override PlatformView<NestedScrollView> CreatePlatformElement()
    {
        var context = AndroidContext.CurrentActivity
            ?? throw new InvalidOperationException(
                "AndroidContext.CurrentActivity is null. " +
                "Ensure MainActivity.OnCreate sets it before constructing views.");

        var scroller = new NestedScrollView(context);

        // 中层：横向。高度 WrapContent，让它随内容长高 —— 纵向滚动范围正是靠这个撑出来的。
        // 用 MxuiHorizontalScrollView：H=Disabled 时让出拦截（见 Scrollable），否则会吃掉内层横向手势。
        var hsv = new MxuiHorizontalScrollView(context);
        scroller.AddView(hsv, new FrameLayout.LayoutParams(
            AViewGroup.LayoutParams.MatchParent,
            AViewGroup.LayoutParams.WrapContent));

        var content = new FrameLayout(context);
        hsv.AddView(content, new FrameLayout.LayoutParams(
            AViewGroup.LayoutParams.WrapContent,
            AViewGroup.LayoutParams.WrapContent));

        _hsv = hsv;
        _content = content;

        return new PlatformView<NestedScrollView>(scroller, nint.Zero, scroller.Dispose);
    }

    protected override void ConnectHandler(IScrollViewer virtualView, PlatformView<NestedScrollView> platformView)
    {
        // 用 .NET 生成的 C# 事件而不是去 implements Java 的 IOnScrollChangeListener ——
        // 后者要求实现类本身是 Java 对象（要派生 Java.Lang.Object），而 handler 不是。
        // （ScrollChange 事件需要 API 23+；本桥 SupportedOSPlatformVersion 是 24，无需版本判断。）
        if (platformView.View is { } scroller) scroller.ScrollChange += OnScrollChange;
        if (_hsv is { } hsv) hsv.ScrollChange += OnScrollChange;
    }

    protected override void DisconnectHandler(IScrollViewer virtualView, PlatformView<NestedScrollView> platformView)
    {
        if (platformView.View is { } scroller)
        {
            scroller.ScrollChange -= OnScrollChange;

            // 背景是本 handler 挂上去的（画在外层视口上），断开时一并撤下 ——
            // 视图可能被复用，留着上一轮的 Drawable 会让它继续按旧画笔绘制。
            scroller.Background = null;
        }
        if (_hsv is { } hsv) hsv.ScrollChange -= OnScrollChange;

        // 填充与贴图缓存住在 painter 里（见 BackgroundPainter.Reset）。
        _painter.Reset();

        // 裁剪缓存归零：断开后可能重连，装配时那次 SetClipToBounds(true) 会重新写下去。
        _clipToBounds = null;

        // 内层刻意保留（断开后可能重连，而 CreatePlatformElement 只跑一次），
        // 但它的子视图要摘干净，否则复用到下一个视图时会白得一批子视图。
        _content?.RemoveAllViews();
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 Android 落地：画在<b>最外层滚动容器</b>上。
    ///
    /// <para>
    /// <b>为什么是外层（视口）而不是内层（内容层）</b>：对齐 WPF 的 <c>ScrollViewer.Background</c>
    /// —— 背景属于"视口"，滚动时它<b>不跟着内容动</b>。本平台的 <c>PlatformView</c>
    /// 恰好就是最外层 <see cref="NestedScrollView"/>（三层结构里的纵向层），
    /// 所以"画外层"在这里就是给 <c>PlatformView.View</c> 上背景，不需要另外找视图。
    /// </para>
    ///
    /// <para>
    /// 支持哪些形态完全由 <see cref="BackgroundPainter"/> 决定 —— 与 <see cref="PanelHandler"/>
    /// 一字不差：纯色（<b>含全透明</b>）、线性渐变、径向渐变、贴图。
    /// 认不出的形态与解码失败降级为"不干预"，<b>绝不抛</b>。
    /// </para>
    ///
    /// <para>
    /// <b>不需要注册映射键</b>：<c>Background</c> 已挂在全局 <see cref="ViewHandler.ViewMapper"/> 上，
    /// 而本类的 <c>ScrollViewerMapper</c> 以它为链式上游 —— 声明能力接口即可生效，
    /// 因此也不会动到那条"键空间恰好是 { Background }"的契约测试。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        _painter.SetBackground(brush);
        _painter.ApplyTo(PlatformView?.View);
    }

    /// <summary>
    /// 原生滚动回调 → <see cref="IScrollViewer.OnScrollOffsetChanged"/>。
    ///
    /// <para>
    /// 两个方向的控件都会调进这里，所以<b>两个偏移都从各自的源头读</b>，
    /// 不用回调参数（不同原生控件的 <c>ScrollChange</c> 事件参数类型不一致，
    /// 这里统一用 <see cref="EventArgs"/> 并从存储的引用读值）：
    /// 纵向读 <c>NestedScrollView.ScrollY</c>、横向读 <c>HorizontalScrollView.ScrollX</c>。
    /// </para>
    /// </summary>
    void OnScrollChange(object? sender, EventArgs e)
    {
        if (VirtualView is not IScrollViewer viewer) return;
        if (PlatformView?.View is not { } scroller) return;
        if (_hsv is not { } hsv) return;

        viewer.OnScrollOffsetChanged(
            Dpi.ToDp(hsv.ScrollX, scroller),
            Dpi.ToDp(scroller.ScrollY, scroller));
    }

    // —— 映射体 ——

    /// <summary>
    /// 自身尺寸：只在用户<b>显式</b>设了尺寸时才动 <c>LayoutParameters</c> ——
    /// 与 <see cref="PanelHandler"/> 的同名方法同一条规则（未设定表示"交给父容器"，
    /// 此时写 WrapContent 会把 SetFrame 刚落好的结果覆盖掉）。
    /// </summary>
    static void MapSize(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler is null || virtualView is null) return;
        var scroller = viewHandler.PlatformView?.View;
        if (scroller is null) return;

        if (virtualView.Width <= 0d && virtualView.Height <= 0d) return;

        var current = scroller.LayoutParameters as FrameLayout.LayoutParams;
        int w = virtualView.Width > 0d
            ? Dpi.ToPx(virtualView.Width, scroller)
            : current?.Width ?? AViewGroup.LayoutParams.WrapContent;
        int h = virtualView.Height > 0d
            ? Dpi.ToPx(virtualView.Height, scroller)
            : current?.Height ?? AViewGroup.LayoutParams.WrapContent;

        if (current is not null
            && current.Width == w
            && current.Height == h
            && current.LeftMargin == 0
            && current.TopMargin == 0) return;

        scroller.LayoutParameters = new FrameLayout.LayoutParams(w, h)
        {
            LeftMargin = current?.LeftMargin ?? 0,
            TopMargin = current?.TopMargin ?? 0,
        };
    }

    static void MapHorizontalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (HorizontalOf(viewHandler) is not { } hsv) return;

        int x = Dpi.ToPx(virtualView.HorizontalOffset, hsv);
        if (hsv.ScrollX != x) hsv.ScrollTo(x, hsv.ScrollY);
    }

    static void MapVerticalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        int y = Dpi.ToPx(virtualView.VerticalOffset, scroller);
        if (scroller.ScrollY != y) scroller.ScrollTo(scroller.ScrollX, y);
    }

    /// <summary>
    /// 内容尺寸 → 内层 <c>FrameLayout</c> 的显式尺寸（物理像素）。
    ///
    /// <para>
    /// 这是本平台"内容尺寸通道"的出口：中层 <c>HorizontalScrollView</c> 高度是
    /// <c>WrapContent</c>，内容层一变高它就跟着变高，纵向滚动范围自然成立；
    /// 横向同理（内容层比视口宽就有横向范围）。
    /// </para>
    /// </summary>
    static void MapContentSize(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (ContentOf(viewHandler) is not { } content) return;

        int w = Dpi.ToPx(virtualView.ExtentWidth, content);
        int h = Dpi.ToPx(virtualView.ExtentHeight, content);

        if (content.LayoutParameters is FrameLayout.LayoutParams lp && lp.Width == w && lp.Height == h)
            return;

        content.LayoutParameters = new FrameLayout.LayoutParams(w, h);
    }

    static void MapScrollBarVisibility(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        scroller.VerticalScrollBarEnabled = IsBarVisible(virtualView.VerticalScrollBarVisibility);
        if (HorizontalOf(viewHandler) is { } hsv)
        {
            // H=Disabled 时让横向层穿透：不拦、不消费手势，否则它会吃掉内层横向滚动器（②/③-轮播）的滑动。
            hsv.Scrollable = virtualView.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled;
            hsv.HorizontalScrollBarEnabled = IsBarVisible(virtualView.HorizontalScrollBarVisibility);
        }
    }

    /// <summary>
    /// 四档压成布尔：<c>Hidden</c> 与 <c>Disabled</c> 都是"不给条"。
    /// 两者剩下的差别（程序化滚动）由 Core 在 <c>ScrollTo</c> 里区分。
    /// </summary>
    static bool IsBarVisible(ScrollBarVisibility visibility)
        => visibility is ScrollBarVisibility.Auto or ScrollBarVisibility.Visible;

    static void MapAdd(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (ContentOf(viewHandler) is not { } content) return;
        if (change.Child.Handler?.PlatformView?.View is not AView childView) return;

        var lp = new FrameLayout.LayoutParams(
            AViewGroup.LayoutParams.WrapContent,
            AViewGroup.LayoutParams.WrapContent);

        if (change.Index >= 0 && change.Index <= content.ChildCount)
            content.AddView(childView, change.Index, lp);
        else
            content.AddView(childView, lp);

        // 同 PanelHandler.MapAdd：WrapContent 挂上来的子视图要补一次 frame，
        // 否则首个子视图可能永远停在 WrapContent（SetFrame 那趟早退了）。
        MxuiPlatformCommands.RefreshChildFrame(change);
    }

    static void MapRemove(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (ContentOf(viewHandler) is not { } content) return;
        if (change.Child.Handler?.PlatformView?.View is not AView childView) return;

        content.RemoveView(childView);
    }

    static void MapClear(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
        => ContentOf(viewHandler)?.RemoveAllViews();

    static MxuiHorizontalScrollView? HorizontalOf(IScrollViewerHandler viewHandler)
        => viewHandler is ScrollViewerHandler self ? self._hsv : null;

    static FrameLayout? ContentOf(IScrollViewerHandler viewHandler)
        => viewHandler is ScrollViewerHandler self ? self._content : null;
}

/// <summary>
/// <see cref="HorizontalScrollView"/> 的薄封装：多了一个 <see cref="Scrollable"/> 开关。
///
/// <para>
/// 原生 <c>HorizontalScrollView</c> 不管父级 <c>ScrollViewer</c> 的横向是否被禁用，都会照常
/// 在 <see cref="OnInterceptTouchEvent"/> 里拦走横向手势。当本层对应的轴是 <c>Disabled</c>
/// （典型如整页纵向滚动器里套一个横向条：整页的横向层无横向范围），它拦到手势后却滚不动，
/// 于是把内层横向滚动器的滑动静默吞掉。把 <see cref="Scrollable"/> 置 false 即让这一层
/// "穿透"——既不拦截也不消费，手势得以落到真正能滚的内层（或交给祖先的纵向层）。
/// </para>
/// </summary>
sealed class MxuiHorizontalScrollView : HorizontalScrollView
{
    public MxuiHorizontalScrollView(Context context) : base(context) { }

    /// <summary>横向是否可滚动。默认 true；<c>Disabled</c> 时置 false 让该层穿透。</summary>
    public bool Scrollable { get; set; } = true;

    public override bool OnInterceptTouchEvent(MotionEvent? e) => Scrollable && base.OnInterceptTouchEvent(e);

    public override bool OnTouchEvent(MotionEvent? e) => Scrollable && base.OnTouchEvent(e);
}
