using AppKit;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Apple;
using MicroSugar.Mxui.Media;
using IScrollViewerHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IScrollViewer, MicroSugar.Mxui.PlatformView<AppKit.NSScrollView>>;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// <see cref="IScrollViewer"/> 的 AppKit 实现：外层 <c>NSScrollView</c> + 内层文档视图。
///
/// <para>
/// <b>内层为什么必须是翻过坐标系的视图</b>：AppKit 默认原点在左下、Y 轴向上，
/// 而 Core 的布局是左上原点、Y 向下。内层用 <see cref="MxuiContainerView"/>
/// （<c>IsFlipped = true</c>）之后，子视图的坐标系才与 Core 一致 ——
/// 与 <see cref="PanelHandler"/> 用的是同一个类，不引入第二种宿主。
/// </para>
///
/// <para>
/// <b>内容尺寸 = 文档视图的 <c>Frame.Size</c></b>：AppKit 没有 <c>ContentSize</c>
/// 这种"声明式内容尺寸"（<c>NSScrollView.ContentSize</c> 是<b>只读</b>的，由文档视图反推），
/// 能滚多远完全由文档视图本身多大决定。所以这里与 iOS 的差别只是"设 <c>Frame</c>
/// 还是设 <c>ContentSize</c>"，语义一致。
/// </para>
///
/// <para>
/// <b>偏移的读写是两台机器</b>：
/// <list type="bullet">
/// <item><b>读</b> <c>ContentView.Bounds.Location</c> —— <c>NSClipView</c> 的 bounds 原点
/// 就是当前可见区在文档坐标系里的位置。</item>
/// <item><b>写</b> <c>ContentView.ScrollToPoint(...)</c> + <c>ReflectScrolledClipView(...)</c> ——
/// 前者挪 clip view，后者让滚动条同步（只调前者滚动条会留在原地）。</item>
/// </list>
/// 单位是<b>点</b>（point），与 Core 的逻辑像素 1:1，本平台不做密度换算。
/// </para>
///
/// <para>
/// <b>滚动事件只能走通知中心</b>：<c>NSClipView</c> 没有"滚动了"的 C# 事件，
/// 标准做法是开 <c>PostsBoundsChangedNotifications</c> 再订阅
/// <c>NSView.BoundsChangedNotification</c>（本桥在 <see cref="ApplicationLifeCycle"/>
/// 里已经用过同一条路 —— 那里不用 <c>NSWindow</c> 的 C# 事件是因为 delegate 已被占用）。
/// 订阅时把 sender 限定成自己的 <c>ContentView</c>，避免收到别人的 bounds 变化。
/// </para>
///
/// <para>
/// <b>滚动条只有两档</b>：<c>HasHorizontalScroller</c> / <c>HasVerticalScroller</c> 是布尔，
/// 所以 <see cref="ScrollBarVisibility.Visible"/> 用 <c>AutohidesScrollers = false</c> 表达
/// （常显），<see cref="ScrollBarVisibility.Auto"/> 用 <c>true</c> 表达（系统默认：不用时藏起来），
/// <see cref="ScrollBarVisibility.Hidden"/> 与 <see cref="ScrollBarVisibility.Disabled"/>
/// 都是 <c>Has*Scroller = false</c>。
/// <b>Disabled 还要额外把那个方向的内容尺寸压到视口大小</b> ——
/// 否则关了滚动条用户照样能滚（滚轮不依赖滚动条）。这与 iOS 用的是同一个手法。
/// </para>
///
/// <para>
/// ⚠️ <b>本机无法运行 macOS</b>：本文件是照绑定元数据 + AppKit 文档语义写的，
/// 编得过但<b>未经实机验证</b>。最可能在实机上需要修的两点：
/// ① 翻转文档视图下 <c>ContentView.Bounds</c> 原点的符号（若实测要取负，改
/// <see cref="OnBoundsChanged"/> 一处即可）；② <c>AutohidesScrollers</c> 的实际观感。
/// 另见 memory：坐标系结论必须实测，勿凭推断。
/// </para>
/// </summary>
public class ScrollViewerHandler : ViewHandler<IScrollViewer, PlatformView<NSScrollView>>, IScrollViewerHandler, IBackgroundSetter, IClipBoundsSetter
{
    public ScrollViewerHandler() : base(ScrollViewerMapper, ScrollViewerCommandMapper) { }

    /// <summary>最近一次下发的 <see cref="IView.ClipToBounds"/>。初值 <c>null</c> = "还没应用过"。</summary>
    bool? _clipToBounds;

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 AppKit 落地：<c>NSView.ClipsToBounds</c>
    /// （与 <see cref="PanelHandler"/> 同一属性）。<c>true</c> = 内容裁在视口内、<c>false</c> = 溢出可见。
    ///
    /// <para>
    /// ⚠️ <b>[待验]</b>：<c>NSScrollView</c> 的内容裁剪在 AppKit 里通常由内部的 <c>NSClipView</c> 承担，
    /// 本属性写在 <c>NSScrollView</c> 自身上的实际效果<b>未经真机验证</b> ——
    /// 与 <see cref="PanelHandler"/> 的 macOS 落地同属"未真机"一档。若真机发现它不生效，
    /// 正确落点应是 <c>NSScrollView.ContentView</c>（那个 <c>NSClipView</c>）的 <c>ClipsToBounds</c>。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        if (_clipToBounds == clipToBounds) return;
        _clipToBounds = clipToBounds;
        if (PlatformView?.View is { } view) view.ClipsToBounds = clipToBounds;
    }

    /// <summary>内层文档视图。不在 <c>PlatformView</c> 里（它只包外层滚动控件）。</summary>
    MxuiContainerView? _document;

    /// <summary>最近一次下发的填充（背景画在外层视口，见 <see cref="IBackgroundSetter.SetBackground"/>）。</summary>
    Brush? _background;

    /// <summary>背景子层（渐变与贴图专用；纯色走原生 <c>DrawsBackground</c>）。</summary>
    CALayer? _fillLayer;
    LinearGradientBrush? _linearGradient;

    /// <summary>
    /// bounds 变化通知的订阅令牌。必须钉住：<c>AddObserver</c> 返回的 token 一旦被回收，
    /// 通知就会被取消（且没有报错，只是"再也收不到"）。
    /// </summary>
    IDisposable? _boundsObserver;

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

    protected override PlatformView<NSScrollView> CreatePlatformElement()
    {
        var scroller = new NSScrollView
        {
            // 不画 AppKit 默认的凹槽边框：其余七平台都没有这个默认边框，
            // 画了会让"同一份 XAML 在不同平台差一圈" —— 这是外观差异，本轮不引入。
            BorderType = NSBorderType.NoBorder,

            // 不自己铺底色：背景由 Core 的 Background 通道决定，此处保持"不干预"。
            DrawsBackground = false,
        };

        var document = new MxuiContainerView();
        scroller.DocumentView = document;
        _document = document;

        return new PlatformView<NSScrollView>(scroller, scroller.Handle, scroller.Dispose);
    }

    protected override void ConnectHandler(IScrollViewer virtualView, PlatformView<NSScrollView> platformView)
    {
        if (platformView.View?.ContentView is not { } clip) return;

        // 必须先开这个开关，否则 clip view 不广播 bounds 变化 —— 一个订阅也收不到。
        clip.PostsBoundsChangedNotifications = true;

        _boundsObserver = WeakViewNotification.Observe(NSView.BoundsChangedNotification,
            this, static (handler, _) => handler.OnBoundsChanged(), clip);
    }

    protected override void DisconnectHandler(IScrollViewer virtualView, PlatformView<NSScrollView> platformView)
    {
        _boundsObserver?.Dispose();
        _boundsObserver = null;

        // 裁剪缓存归零：断开后可能重连，装配时那次 SetClipToBounds(true) 会重新写下去。
        _clipToBounds = null;

        if (platformView.View?.ContentView is { } clip) clip.PostsBoundsChangedNotifications = false;

        // 内层刻意保留（断开后可能重连，而 CreatePlatformElement 只跑一次）；
        // 子视图要摘干净，否则复用到下一个视图时会白得一批子视图。
        if (_document is { } document)
        {
            foreach (var sub in document.Subviews.ToArray()) sub.RemoveFromSuperview();
        }

        RemoveFillLayer();
        _background = null;
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 AppKit 落地：画在<b>外层</b> <c>NSScrollView</c> 上。
    ///
    /// <para>
    /// <b>画哪一层</b>：<c>NSScrollView</c> 自己不动（动的是它里面的 <c>NSClipView</c>
    /// 与文档视图），所以画在它身上 ⇒ 固定在视口、<b>不随内容滚动</b>
    /// （对齐 WPF，与其余七个桥同一约定）。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="PanelHandler"/> 的一处差别</b>：纯色走原生
    /// <c>DrawsBackground</c> + <c>BackgroundColor</c>（<c>NSScrollView</c> 自带这一对属性），
    /// 而不是 layer 的 <c>BackgroundColor</c> —— 前者是平台为"滚动容器底色"准备的正路，
    /// 也天然位于视口。渐变与贴图仍然走背景子层，并复用同一批共享实现
    /// （<see cref="GradientLayers"/> / <see cref="ImageLayers"/>）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>待设备验证（本条是推理，不是实测结论）</b>：<see cref="GradientLayers"/> 假定宿主图层
    /// 是<b>翻过的</b>（AppKit 会把 <c>GeometryFlipped</c> 设成与 <c>IsFlipped</c> 一致，而
    /// <see cref="MxuiContainerView"/> 是 flipped）。<c>NSScrollView</c> 不 flipped，
    /// 于是渐变有可能上下颠倒。<b>怎么证伪</b>：在设备上给滚动容器设一个"上红下蓝"的线性渐变，
    /// 与 Android（已实测）对比；若方向相反，修法是在 <see cref="AttachFillLayer"/> 里
    /// 在宿主与渐变层之间插一个 <c>GeometryFlipped = true</c> 的中间层
    /// （不要改 <c>scroller.Layer.GeometryFlipped</c> —— 那会把内容层一起翻掉）。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } scroller) return;
        _background = brush;

        if (brush is LinearGradientBrush gradient)
        {
            scroller.WantsLayer = true;
            if (scroller.Layer is not { } host) return;

            SetNativeBackground(scroller, null);
            _linearGradient = GradientLayers.Apply(EnsureGradientLayer(host), gradient, scroller.Bounds);
            return;
        }

        if (brush is RadialGradientBrush radial)
        {
            scroller.WantsLayer = true;
            if (scroller.Layer is not { } host) return;

            SetNativeBackground(scroller, null);
            _linearGradient = null;
            ApplyGradient(EnsureGradientLayer(host), radial);
            return;
        }

        if (brush is ImageBrush image)
        {
            scroller.WantsLayer = true;
            if (scroller.Layer is not { } host) return;

            // 底色清成 nil：贴图可能带 alpha（要跟下层混色），也可能因 Uniform 留白。
            SetNativeBackground(scroller, null);

            // 解码失败时 ImageLayers.Apply 不抛异常，只让子层保持空白 ——
            // 与"认不出的形态降级为不干预"是同一种失败观。
            _linearGradient = null;
            ImageLayers.Apply(EnsureImageLayer(host), image);
            return;
        }

        // 纯色 / 不干预 / 认不出的形态：撤下背景子层，交回原生属性。
        RemoveFillLayer();

        // null（不干预）与"本平台画不了的形态"收敛到同一个动作：关掉自绘底色
        // = 回到 CreatePlatformElement 时的"不干预"。
        SetNativeBackground(scroller, brush.TryGetSolid(out var c) ? c : null);
    }

    /// <summary>
    /// 开关 <c>NSScrollView.DrawsBackground</c> 并写 <c>BackgroundColor</c>。
    /// 传 <c>null</c> = 不干预（关掉）—— 让下层透出来，这正是"透明"在本平台的表现。
    /// </summary>
    static void SetNativeBackground(NSScrollView scroller, Color? color)
    {
        if (color is not { } c)
        {
            scroller.DrawsBackground = false;
            return;
        }

        // 用 NSColor 过渡再取 CGColor（理由见 PanelHandler 的同名注释：绕开 CGColor 的版本差异）。
        scroller.BackgroundColor = c.ToNSColor();
        scroller.DrawsBackground = true;
    }

    CAGradientLayer EnsureGradientLayer(CALayer host)
        => _fillLayer as CAGradientLayer ?? (CAGradientLayer)AttachFillLayer(host, new CAGradientLayer());

    CALayer EnsureImageLayer(CALayer host)
        => _fillLayer is { } existing && existing is not CAGradientLayer
            ? existing
            : AttachFillLayer(host, new CALayer());

    /// <summary>把子层换成 <paramref name="layer"/> 并插到最底层（索引 0 = 背景的位置）。</summary>
    CALayer AttachFillLayer(CALayer host, CALayer layer)
    {
        RemoveFillLayer();

        layer.Frame = host.Bounds;

        // 贴图和径向渐变随宿主自动伸缩。线性渐变由尺寸回调同时更新 Frame 和渐变轴。
        layer.AutoresizingMask = CAAutoresizingMask.WidthSizable | CAAutoresizingMask.HeightSizable;

        host.InsertSublayer(layer, 0);
        _fillLayer = layer;
        return layer;
    }

    static void ApplyGradient(CAGradientLayer layer, RadialGradientBrush gradient)
        => GradientLayers.Apply(layer, gradient);

    void RemoveFillLayer()
    {
        _linearGradient = null;
        var layer = _fillLayer;
        if (layer is null) return;

        _fillLayer = null;
        layer.RemoveFromSuperLayer();
        layer.Dispose();
    }

    /// <summary>
    /// clip view 的 bounds 变了 → 上报偏移。
    ///
    /// <para>
    /// 报的是<b>平台 clamp 之后</b>的值，桥不再夹第二次 —— 与其余七桥同一条契约：
    /// 平台是偏移的唯一真相源，回灌值原样接受。
    /// </para>
    /// </summary>
    void OnBoundsChanged()
    {
        if (VirtualView is not IScrollViewer viewer) return;
        if (PlatformView?.View is not { ContentView: { } clip }) return;
        SyncFillLayerFrame();

        var origin = clip.Bounds.Location;
        viewer.OnScrollOffsetChanged(origin.X, origin.Y);
    }

    void SyncFillLayerFrame()
    {
        if (_linearGradient is { } brush && _fillLayer is { } layer && PlatformView?.View is { } scroller)
            AppleLinearGradientLayer.SetFrame(layer, scroller.Bounds, brush);
    }

    // —— 映射体 ——

    static void MapWidth(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        nfloat w = (nfloat)virtualView.Width;
        var frame = scroller.Frame;
        if (frame.Width != w) scroller.Frame = new CGRect(frame.X, frame.Y, w, frame.Height);
        if (viewHandler is ScrollViewerHandler handler) handler.SyncFillLayerFrame();
    }

    static void MapHeight(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        nfloat h = (nfloat)virtualView.Height;
        var frame = scroller.Frame;
        if (frame.Height != h) scroller.Frame = new CGRect(frame.X, frame.Y, frame.Width, h);
        if (viewHandler is ScrollViewerHandler handler) handler.SyncFillLayerFrame();
    }

    static void MapHorizontalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        if (scroller.ContentView is not { } clip) return;

        var target = new CGPoint((nfloat)virtualView.HorizontalOffset, clip.Bounds.Location.Y);
        if (clip.Bounds.Location != target)
        {
            clip.ScrollToPoint(target);
            scroller.ReflectScrolledClipView(clip);
        }
    }

    static void MapVerticalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        if (scroller.ContentView is not { } clip) return;

        var target = new CGPoint(clip.Bounds.Location.X, (nfloat)virtualView.VerticalOffset);
        if (clip.Bounds.Location != target)
        {
            clip.ScrollToPoint(target);
            scroller.ReflectScrolledClipView(clip);
        }
    }

    /// <summary>
    /// 内容尺寸 → 文档视图的 <c>Frame.Size</c>。
    ///
    /// <para>
    /// <b>值为 NaN 时归零</b>：Core 在还没测量完时会给出 NaN，
    /// 而 <c>nfloat</c> 收到 NaN 会让 AppKit 的布局进入未定义状态 —— 与其余桥同一处理。
    /// </para>
    ///
    /// <para>
    /// <b>文档视图的位置不动</b>：只有尺寸在变。它相对 clip view 的位置由
    /// AppKit 在滚动时自己维护（这也是子视图坐标稳定的前提）。
    /// </para>
    /// </summary>
    static void MapContentSize(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler is not ScrollViewerHandler self) return;
        if (self._document is not { } document) return;

        double w = virtualView.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled
            ? NaNToZero(virtualView.ViewportWidth)
            : NaNToZero(virtualView.ExtentWidth);
        double h = virtualView.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled
            ? NaNToZero(virtualView.ViewportHeight)
            : NaNToZero(virtualView.ExtentHeight);

        var size = new CGSize((nfloat)w, (nfloat)h);
        if (document.Frame.Size != size) document.SetFrameSize(size);
    }

    static void MapScrollBarVisibility(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        scroller.HasHorizontalScroller = virtualView.HorizontalScrollBarVisibility
            is ScrollBarVisibility.Auto or ScrollBarVisibility.Visible;
        scroller.HasVerticalScroller = virtualView.VerticalScrollBarVisibility
            is ScrollBarVisibility.Auto or ScrollBarVisibility.Visible;

        // 只要有一个方向要"常显"就不能自动隐藏 —— AutohidesScrollers 是两个方向共用的一个开关，
        // 它无法分别表达"横向常显、纵向自动"。
        scroller.AutohidesScrollers =
            virtualView.HorizontalScrollBarVisibility != ScrollBarVisibility.Visible
            && virtualView.VerticalScrollBarVisibility != ScrollBarVisibility.Visible;

        // 单个方向禁用靠"把那个方向的内容尺寸压到视口"实现（见类型注释），
        // 所以策略一变，内容尺寸就要重算。
        MapContentSize(viewHandler, virtualView);
    }

    static void MapAdd(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (DocumentOf(viewHandler) is not { } document) return;
        if (change.Child.Handler?.PlatformView?.View is not NSView child) return;

        // 与 PanelHandler 同一套路：AppKit 没有"按索引插入"，只有"相对某个兄弟的上/下"。
        // 先 AddSubview（默认最上层），再按需要挪到正确位置。
        document.AddSubview(child);

        if (change.Index < 0) return;

        var siblings = virtualView.Children;
        if (change.Index < siblings.Count - 1
            && siblings[change.Index + 1].Handler?.PlatformView?.View is NSView next
            && next.Superview == document)
        {
            document.AddSubview(child, NSWindowOrderingMode.Below, next);
        }
    }

    static void MapRemove(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (change.Child.Handler?.PlatformView?.View is not NSView child) return;

        child.RemoveFromSuperview();
    }

    static void MapClear(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (DocumentOf(viewHandler) is not { } document) return;
        foreach (var sub in document.Subviews.ToArray()) sub.RemoveFromSuperview();
    }

    static void MapSetFrame(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        var frame = new CGRect(rect.X, rect.Y, rect.Width, rect.Height);
        if (scroller.Frame != frame) scroller.Frame = frame;

        if (viewHandler is ScrollViewerHandler handler) handler.SyncFillLayerFrame();

        // 内容尺寸顺手刷一次，与其余桥同一手法，避免两条通道脱节。
        MapContentSize(viewHandler, virtualView);
    }

    static MxuiContainerView? DocumentOf(IScrollViewerHandler viewHandler)
        => viewHandler is ScrollViewerHandler self ? self._document : null;

    static double NaNToZero(double value) => double.IsNaN(value) ? 0d : value;
}
