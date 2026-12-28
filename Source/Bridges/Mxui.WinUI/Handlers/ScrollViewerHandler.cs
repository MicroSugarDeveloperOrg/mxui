using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MicroSugar.Mxui.Media;
using IScrollViewerHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IScrollViewer, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Controls.ScrollViewer>>;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// <see cref="IScrollViewer"/> 的 WinUI 实现：外层 <c>ScrollViewer</c> + 内层 <c>Canvas</c>。
///
/// <para>
/// 内层用 <c>Canvas</c> 是因为它与 <see cref="PanelHandler"/> 的平台视图<b>同型</b>：
/// Core 子视图的定位走的是 <c>Canvas.SetLeft/SetTop</c> 附加属性，
/// 而附加属性只有在<b>直接父级是 Canvas</b> 时才生效 —— 内层换成别的容器，
/// 所有子视图会一起失去定位。于是"子视图怎么摆"这件事一行都不用改。
/// </para>
///
/// <para>
/// <b>偏移是"读属性、写方法"的不对称结构</b>：
/// <c>HorizontalOffset</c> / <c>VerticalOffset</c> 在 WinUI 里是<b>只读</b>依赖属性，
/// 程序化滚动必须走 <c>ChangeView</c>。这是八个平台里唯一"读写不是同一个成员"的一个，
/// 其余平台要么都是属性、要么都是方法。
/// </para>
///
/// <para>
/// <b>滚动条四档本平台能全额表达</b>：WinUI 的 <c>ScrollBarVisibility</c> 枚举恰好也是
/// <c>Auto</c> / <c>Disabled</c> / <c>Hidden</c> / <c>Visible</c> 四个成员，
/// 连"Disabled = 不显示且不让滚"的语义都与本框架的定义一致 —— 无需任何降级。
/// </para>
/// </summary>
public class ScrollViewerHandler : ViewHandler<IScrollViewer, PlatformView<ScrollViewer>>, IScrollViewerHandler, IBackgroundSetter, IClipBoundsSetter
{
    public ScrollViewerHandler() : base(ScrollViewerMapper, ScrollViewerCommandMapper) { }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 WinUI 落地：<b>两个方向都是无操作</b>。
    ///
    /// <para>
    /// 外层是 <c>Microsoft.UI.Xaml.Controls.ScrollViewer</c> —— 它的内容由模板里的
    /// <c>ScrollContentPresenter</c> <b>恒裁</b>（这正是滚动视口的实现方式），所以 <c>true</c> 是既成事实。
    /// <c>false</c> 则<b>无可表达路径</b>：<c>UIElement.Clip</c> 只能"再加一层裁剪"，
    /// 撤掉它并不会让 presenter 停止裁剪。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 这与 <see cref="PanelHandler"/> 的 WinUI 落地<b>不同</b>：那里的载体是 <c>Canvas</c>
    /// （没有内建裁剪），所以用 <c>Clip</c> 是真落地；这里若照抄就是"假装做了" ——
    /// 本桥如实无操作。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // 两个方向都无事可做：true 由 ScrollContentPresenter 恒成立，false 无可表达路径。
    }

    /// <summary>内层内容层。不在 <c>PlatformView</c> 里（它只包外层滚动控件）。</summary>
    Canvas? _content;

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

    protected override PlatformView<ScrollViewer> CreatePlatformElement()
    {
        var scroller = new ScrollViewer();

        var content = new Canvas();
        scroller.Content = content;
        _content = content;

        return new PlatformView<ScrollViewer>(scroller, nint.Zero, default!);
    }

    protected override void ConnectHandler(IScrollViewer virtualView, PlatformView<ScrollViewer> platformView)
    {
        if (platformView.View is { } scroller) scroller.ViewChanged += OnViewChanged;
    }

    protected override void DisconnectHandler(IScrollViewer virtualView, PlatformView<ScrollViewer> platformView)
    {
        if (platformView.View is { } scroller) scroller.ViewChanged -= OnViewChanged;

        // 内层刻意保留（断开后可能重连，而 CreatePlatformElement 只跑一次），
        // 但它的子控件要摘干净，否则复用到下一个视图时会白得一批子控件。
        _content?.Children.Clear();

        if (platformView.View is { } s) s.ClearValue(Microsoft.UI.Xaml.Controls.Control.BackgroundProperty);
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 WinUI 落地：画在<b>外层视口</b>（<c>ScrollViewer</c> 自己）。
    ///
    /// <para>
    /// <b>画哪一层是这里唯一的决定</b>：画外层视口 ⇒ 背景固定在视口、<b>不随内容滚动</b>
    /// （对齐 WPF，与其余七个桥同一约定）。而"怎么画"一行都不用新写 ——
    /// 直接复用 <see cref="PanelHandler.ToWinUIFillBrush"/>（纯色 / 线性渐变 / 径向渐变 /
    /// 贴图全支持，两个渐变都是零换算），于是支持形态与 <c>Panel</c> 完全一致。
    /// </para>
    ///
    /// <para>
    /// <b>不干预与认不出的形态收敛到同一个动作</b>：清掉本地值让主题重新接管
    /// —— 这正是"透明"在本平台的表现（不是画一层透明上去）。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } scroller) return;

        var fill = PanelHandler.ToWinUIFillBrush(brush);
        if (fill is null)
        {
            scroller.ClearValue(Microsoft.UI.Xaml.Controls.Control.BackgroundProperty);
            return;
        }

        scroller.Background = fill;
    }

    /// <summary>
    /// <c>ViewChanged</c> → <see cref="IScrollViewer.OnScrollOffsetChanged"/>。
    /// 报的是平台 clamp 之后的最终值，桥不夹第二次。
    /// </summary>
    void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (VirtualView is not IScrollViewer viewer) return;
        if (PlatformView?.View is not { } scroller) return;

        viewer.OnScrollOffsetChanged(scroller.HorizontalOffset, scroller.VerticalOffset);
    }

    // —— 映射体 ——

    static void MapWidth(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        double w = virtualView.Width;
        if (double.IsNaN(scroller.Width) || Math.Abs(scroller.Width - w) > 1e-6) scroller.Width = w;
    }

    static void MapHeight(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        double h = virtualView.Height;
        if (double.IsNaN(scroller.Height) || Math.Abs(scroller.Height - h) > 1e-6) scroller.Height = h;
    }

    /// <summary>
    /// 程序化滚动。<b>必须走 <c>ChangeView</c></b>（偏移属性是只读的）。
    ///
    /// <para>
    /// <c>disableAnimation: true</c> —— 本框架的 <c>ScrollTo</c> 契约就是"立即跳过去"，
    /// 平滑动画留到将来单独开 API；交给平台的动画还会让"滚动结束了没"变得不可知。
    /// </para>
    ///
    /// <para>
    /// 只在值真的不同时才调：<c>ChangeView</c> 会触发 <c>ViewChanged</c>，
    /// 而 Core 的闸门虽然拦得住倒流，但每趟布局都白调一次没有必要。
    /// </para>
    /// </summary>
    static void MapHorizontalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        if (Math.Abs(scroller.HorizontalOffset - virtualView.HorizontalOffset) < 1e-6) return;

        scroller.ChangeView(virtualView.HorizontalOffset, null, null, true);
    }

    static void MapVerticalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        if (Math.Abs(scroller.VerticalOffset - virtualView.VerticalOffset) < 1e-6) return;

        scroller.ChangeView(null, virtualView.VerticalOffset, null, true);
    }

    /// <summary>
    /// 内容尺寸 → 内层 <c>Canvas</c> 的显式宽高。
    /// WinUI 的滚动范围由内容元素的实际尺寸算出，所以设它即可（不需要像 GTK 那样另找出口）。
    ///
    /// <para>
    /// <b>NaN 不能写进去</b>：Core 在还没测量出内容时会给出 NaN，
    /// 而 WinUI 的元素尺寸为 NaN 表示"自动"，滚动范围会因此塌成 0 —— 这里统一当 0 处理。
    /// </para>
    /// </summary>
    static void MapContentSize(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (ContentOf(viewHandler) is not { } content) return;

        double w = double.IsNaN(virtualView.ExtentWidth) ? 0d : virtualView.ExtentWidth;
        double h = double.IsNaN(virtualView.ExtentHeight) ? 0d : virtualView.ExtentHeight;

        if (double.IsNaN(content.Width) || Math.Abs(content.Width - w) > 1e-6) content.Width = w;
        if (double.IsNaN(content.Height) || Math.Abs(content.Height - h) > 1e-6) content.Height = h;
    }

    /// <summary>
    /// 滚动条策略 → WinUI 的同名枚举。四档全额对应，本平台<b>没有任何降级</b> ——
    /// 这是八个平台里唯一一个能完整表达 <see cref="ScrollBarVisibility"/> 的。
    ///
    /// <para>
    /// <b>枚举名必须全限定</b>：<c>Microsoft.UI.Xaml.Controls</c> 里也有一个
    /// <c>ScrollBarVisibility</c>，而本文件所在的命名空间在 <c>MicroSugar.Mxui.*</c> 之下，
    /// 简写会先解析到框架自己的那个 —— 那是<b>静默</b>用错（两个枚举的成员名大部分重合），
    /// 不会报错。
    /// </para>
    /// </summary>
    static void MapScrollBarVisibility(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        scroller.HorizontalScrollBarVisibility = ResolveVisibility(virtualView.HorizontalScrollBarVisibility);
        scroller.VerticalScrollBarVisibility = ResolveVisibility(virtualView.VerticalScrollBarVisibility);
    }

    static Microsoft.UI.Xaml.Controls.ScrollBarVisibility ResolveVisibility(ScrollBarVisibility visibility)
    {
        switch (visibility)
        {
            case ScrollBarVisibility.Visible: return Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Visible;
            case ScrollBarVisibility.Hidden: return Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Hidden;
            case ScrollBarVisibility.Disabled: return Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Disabled;
            default: return Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Auto;
        }
    }

    static void MapAdd(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (ContentOf(viewHandler) is not { } content) return;
        if (change.Child.Handler?.PlatformView?.View is not UIElement child) return;

        // 后加的画在上面 —— 与 Core 的顺序语义一致（见 PanelHandler.MapAdd 的说明）。
        if (change.Index >= 0 && change.Index <= content.Children.Count)
            content.Children.Insert(change.Index, child);
        else
            content.Children.Add(child);
    }

    static void MapRemove(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (ContentOf(viewHandler) is not { } content) return;
        if (change.Child.Handler?.PlatformView?.View is not UIElement child) return;

        content.Children.Remove(child);
    }

    static void MapClear(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
        => ContentOf(viewHandler)?.Children.Clear();

    static void MapSetFrame(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        Canvas.SetLeft(scroller, rect.X);
        Canvas.SetTop(scroller, rect.Y);

        if (double.IsNaN(scroller.Width) || Math.Abs(scroller.Width - rect.Width) > 1e-6)
            scroller.Width = rect.Width;
        if (double.IsNaN(scroller.Height) || Math.Abs(scroller.Height - rect.Height) > 1e-6)
            scroller.Height = rect.Height;

        // 内容尺寸顺手刷一次，与其余桥同一手法，避免两条通道脱节。
        MapContentSize(viewHandler, virtualView);
    }

    /// <summary>取内层内容层。映射体是静态的，只能从 handler 实例上拿私有字段。</summary>
    static Canvas? ContentOf(IScrollViewerHandler viewHandler)
        => viewHandler is ScrollViewerHandler self ? self._content : null;
}
