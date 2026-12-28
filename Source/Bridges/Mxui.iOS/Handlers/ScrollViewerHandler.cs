using CoreAnimation;
using CoreGraphics;
using MicroSugar.Mxui.Apple;
using MicroSugar.Mxui.Media;
using UIKit;
using IScrollViewerHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IScrollViewer, MicroSugar.Mxui.PlatformView<UIKit.UIScrollView>>;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// <see cref="IScrollViewer"/> 的 UIKit 实现：外层 <c>UIScrollView</c> + 内层内容 <c>UIView</c>。
///
/// <para>
/// 内层用普通 <c>UIView</c>：子视图在 iOS 上由<b>各自的</b> <c>UIView.Frame</c> 定位
/// （与 <see cref="PanelHandler"/> 同一条路），所以内层只要是任何 UIView 都成立 ——
/// 不需要自定义布局容器。
/// </para>
///
/// <para>
/// <b>内容尺寸必须写给 <c>ContentSize</c>，同时也要写给内层 view 的 <c>Frame</c></b>：
/// 前者决定"能滚多远"，后者决定"子视图的坐标系有多大"。只设前者的话，
/// 子视图仍被摆在内层 view 的 bounds 里，超出部分会被裁掉（iOS 默认不裁剪子视图
/// 但内层 view 的 bounds 只有视口那么大，坐标语义就乱了）。
/// </para>
///
/// <para>
/// <b>偏移的读写是同一个成员</b>（<c>ContentOffset</c>），单位是<b>点</b>（point）——
/// 与 Core 的逻辑像素 1:1，本平台不需要密度换算（这是与 Android 唯一的实质差别）。
/// </para>
///
/// <para>
/// <b>滚动条：iOS 没有"常驻滚动条"这回事</b>。<c>ShowsHorizontalScrollIndicator</c> /
/// <c>ShowsVerticalScrollIndicator</c> 只控制<b>滚动时是否闪一下指示条</b>，
/// 它既不常显也不占位。所以 <see cref="ScrollBarVisibility.Visible"/> 与
/// <see cref="ScrollBarVisibility.Auto"/> 在本平台是同一个结果。
/// <see cref="ScrollBarVisibility.Disabled"/> 额外把该方向的 <c>ContentSize</c>
/// 压到视口大小 —— 这是本平台让"某个方向真的滚不动"的唯一手段
/// （<c>ScrollEnabled</c> 是整体的，不分方向）。
/// </para>
/// </summary>
public class ScrollViewerHandler : ViewHandler<IScrollViewer, PlatformView<UIScrollView>>, IScrollViewerHandler, IBackgroundSetter, IClipBoundsSetter
{
    public ScrollViewerHandler() : base(ScrollViewerMapper, ScrollViewerCommandMapper) { }

    /// <summary>最近一次下发的 <see cref="IView.ClipToBounds"/>。初值 <c>null</c> = "还没应用过"。</summary>
    bool? _clipToBounds;

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 UIKit 落地：<c>UIScrollView.ClipsToBounds</c>（<c>UIView</c> 的属性）。
    ///
    /// <para>
    /// <c>UIScrollView</c> 的 <c>ClipsToBounds</c> 默认就是 <c>true</c>（与 <c>UIView</c> 的 <c>false</c> 相反），
    /// 所以 <c>true</c> 是既成事实、<c>false</c> 才真正改变行为 —— 让内容溢出视口显示。
    /// <b>滚动仍然可用</b>：滚动由 <c>ContentOffset</c> 驱动，与裁剪是两个独立旋钮
    /// （这正是 iOS/macOS 与 WinForms/GTK3/Wasm 的分水岭：后者的裁剪与滚动是同一机制）。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        if (_clipToBounds == clipToBounds) return;
        _clipToBounds = clipToBounds;
        if (PlatformView?.View is { } view) view.ClipsToBounds = clipToBounds;
    }

    /// <summary>内层内容层。不在 <c>PlatformView</c> 里（它只包外层滚动控件）。</summary>
    UIView? _content;

    /// <summary>最近一次下发的填充（背景画在外层视口，见 <see cref="IBackgroundSetter.SetBackground"/>）。</summary>
    Brush? _background;

    /// <summary>背景子层（渐变与贴图专用；纯色走原生 <c>BackgroundColor</c>）。</summary>
    CALayer? _fillLayer;
    LinearGradientBrush? _linearGradient;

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

    protected override PlatformView<UIScrollView> CreatePlatformElement()
    {
        var scroller = new UIScrollView();

        var content = new UIView();
        scroller.AddSubview(content);
        _content = content;

        return new PlatformView<UIScrollView>(scroller, scroller.Handle.Handle, scroller.Dispose);
    }

    private EventHandler? _onScrolled;
    protected override void ConnectHandler(IScrollViewer virtualView, PlatformView<UIScrollView> platformView)
    {
        if (platformView.View is { } scroller) scroller.Scrolled += _onScrolled = WeakViewNotification.Handler(this,
                static (handler, sender, args) => handler.OnScrolled(sender, args),
                static (sender, callback) => ((UIScrollView)sender).Scrolled -= callback);
    }

    protected override void DisconnectHandler(IScrollViewer virtualView, PlatformView<UIScrollView> platformView)
    {
        if (platformView.View is { } scroller) scroller.Scrolled -= _onScrolled;

        // 内层刻意保留（断开后可能重连，而 CreatePlatformElement 只跑一次）；
        // 子视图要摘干净，否则复用到下一个视图时会白得一批子视图。
        if (_content is { } content)
        {
            foreach (var sub in content.Subviews) sub.RemoveFromSuperview();
        }

        RemoveFillLayer();
        _background = null;

        // 裁剪缓存归零：断开后可能重连，装配时那次 SetClipToBounds(true) 会重新写下去。
        _clipToBounds = null;
    }

    /// <summary>
    /// 原生滚动回调 → <see cref="IScrollViewer.OnScrollOffsetChanged"/>。
    /// 报的是平台 clamp 之后的最终值，桥不夹第二次。
    /// </summary>
    void OnScrolled(object? sender, System.EventArgs e)
    {
        if (VirtualView is not IScrollViewer viewer) return;
        if (PlatformView?.View is not { } scroller) return;

        var offset = scroller.ContentOffset;
        viewer.OnScrollOffsetChanged(offset.X, offset.Y);

        // 背景子层要跟着"当前可见的那一块"走 —— 理由与取值见 SyncFillLayerFrame。
        SyncFillLayerFrame();
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 UIKit 落地：画在<b>外层</b> <c>UIScrollView</c> 上。
    ///
    /// <para>
    /// 形态与 <see cref="PanelHandler"/> 完全一致（纯色 → <c>BackgroundColor</c>；
    /// 线性/径向渐变 → <c>CAGradientLayer</c>；贴图 → <c>CALayer.Contents</c>），
    /// 绘制本身也复用同一批共享实现（<see cref="GradientLayers"/> / <see cref="ImageLayers"/>）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>本控件多出来的唯一一件事：背景子层必须跟着滚动补偿</b>（见
    /// <see cref="SyncFillLayerFrame"/>）。<c>UIScrollView</c> 是靠改 <c>Bounds.origin</c>
    /// 来搬内容的，子层一旦按"布局那一刻的 Bounds"定死，滚动时它会跟着内容一起滑走。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } view) return;
        _background = brush;

        if (brush is LinearGradientBrush gradient)
        {
            view.BackgroundColor = null;
            _linearGradient = GradientLayers.Apply(EnsureGradientLayer(view), gradient, view.Bounds);
            return;
        }

        if (brush is RadialGradientBrush radial)
        {
            view.BackgroundColor = null;
            _linearGradient = null;
            ApplyGradient(EnsureGradientLayer(view), radial);
            SyncFillLayerFrame();
            return;
        }

        if (brush is ImageBrush image)
        {
            view.BackgroundColor = null;   // 让带 alpha 的贴图与下层混色
            _linearGradient = null;
            ImageLayers.Apply(EnsureImageLayer(view), image);
            SyncFillLayerFrame();
            return;
        }

        // 纯色 / 不干预 / 认不出的形态：撤下背景子层，交回原生属性。
        RemoveFillLayer();

        view.BackgroundColor = brush.TryGetSolid(out var c)
            ? UIColor.FromRGBA(c.R, c.G, c.B, c.A)
            : null;
    }

    /// <summary>
    /// 把背景子层的 <c>Frame</c> 对齐到"此刻可见的那一块"。
    ///
    /// <para>
    /// <b>为什么是 <c>Bounds</c> 而不是 <c>(0,0,W,H)</c></b>：<c>UIScrollView</c> 滚动时
    /// 改的是 <c>Bounds.origin</c>，而子层的 <c>Frame</c> 活在<b>父层的 bounds 坐标系</b>里。
    /// 写 <c>Bounds</c>（= 偏移 + 视口尺寸）等于"内容坐标里当前可见的那块"，
    /// 合成时正好落回视口 —— 背景于是<b>固定不动</b>，与"画外层视口"的约定一致
    /// （对齐 WPF，与其余七个桥同一约定）。
    /// </para>
    ///
    /// <para>
    /// <b>怎么证伪</b>（本条是推理，未经设备实测 —— iOS 侧目前只能保证编过）：
    /// 在有设备的机器上给滚动容器设一个纯色以外的渐变背景，滚到底后若背景跟着滑走
    /// （或露出空白），说明补偿方向反了，改成 <c>Bounds</c> 取负偏移即可。
    /// </para>
    /// </summary>
    void SyncFillLayerFrame()
    {
        if (_fillLayer is null) return;
        if (PlatformView?.View is not { } scroller) return;
        AppleLinearGradientLayer.SetFrame(_fillLayer, scroller.Bounds, _linearGradient);
    }

    CAGradientLayer EnsureGradientLayer(UIView view)
        => _fillLayer as CAGradientLayer ?? (CAGradientLayer)AttachFillLayer(view, new CAGradientLayer());

    CALayer EnsureImageLayer(UIView view)
        => _fillLayer is { } existing && existing is not CAGradientLayer
            ? existing
            : AttachFillLayer(view, new CALayer());

    /// <summary>把子层换成 <paramref name="layer"/> 并插到最底层（索引 0 = 背景的位置）。</summary>
    CALayer AttachFillLayer(UIView view, CALayer layer)
    {
        RemoveFillLayer();

        layer.Frame = view.Bounds;
        view.Layer.InsertSublayer(layer, 0);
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

        var target = new CGPoint((nfloat)virtualView.HorizontalOffset, scroller.ContentOffset.Y);
        if (scroller.ContentOffset != target) scroller.SetContentOffset(target, false);
    }

    static void MapVerticalOffset(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        var target = new CGPoint(scroller.ContentOffset.X, (nfloat)virtualView.VerticalOffset);
        if (scroller.ContentOffset != target) scroller.SetContentOffset(target, false);
    }

    /// <summary>
    /// 内容尺寸 → <c>ContentSize</c> 与内层 <c>Frame</c>。
    ///
    /// <para>
    /// <b>值为 NaN 时归零</b>：Core 在还没测量完时会给出 NaN，
    /// 而 <c>nfloat</c> 收到 NaN 会让 UIKit 的布局进入未定义状态 —— 与 WinUI 侧同样的处理。
    /// </para>
    /// </summary>
    static void MapContentSize(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;
        if (ContentOf(viewHandler) is not { } content) return;

        // 禁用方向上把内容尺寸压到"视口实际尺寸"，让该方向真的滚不动。
        // 这里不能用 Core 的 ViewportWidth/ViewportHeight：那是 Measure 阶段按约束算的，
        // 可能与 Arrange 后落到 scroller 上的真实 Bounds 不一致（Grid 的 measure 约束
        // 与 arrange 槽位可能不同源）。以平台实际 bounds 为准，才不会出现"禁用了横向
        // 但内容还是比视口宽、结果横纵都能滚"的错位。
        double viewportW = scroller.Bounds.Width > 0 ? scroller.Bounds.Width : NaNToZero(virtualView.ViewportWidth);
        double viewportH = scroller.Bounds.Height > 0 ? scroller.Bounds.Height : NaNToZero(virtualView.ViewportHeight);

        double w = virtualView.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled
            ? viewportW
            : NaNToZero(virtualView.ExtentWidth);
        double h = virtualView.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled
            ? viewportH
            : NaNToZero(virtualView.ExtentHeight);

        var size = new CGSize((nfloat)w, (nfloat)h);
        if (scroller.ContentSize != size) scroller.ContentSize = size;

        // 内层的 frame 与 ContentSize 同尺寸：子视图的坐标系就是内容坐标系。
        var frame = new CGRect(CGPoint.Empty, size);
        if (content.Frame != frame) content.Frame = frame;
    }

    static void MapScrollBarVisibility(IScrollViewerHandler viewHandler, IScrollViewer virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } scroller) return;

        scroller.ShowsHorizontalScrollIndicator = virtualView.HorizontalScrollBarVisibility
            is ScrollBarVisibility.Auto or ScrollBarVisibility.Visible;
        scroller.ShowsVerticalScrollIndicator = virtualView.VerticalScrollBarVisibility
            is ScrollBarVisibility.Auto or ScrollBarVisibility.Visible;

        // 两个方向都禁用时整体关掉滚动 —— 这是 ScrollEnabled 唯一能表达的粒度。
        scroller.ScrollEnabled =
            virtualView.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled
            || virtualView.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled;

        // 单个方向禁用靠"把那个方向的内容尺寸压到视口"来实现（见类型注释），
        // 所以策略一变，内容尺寸就要重算。
        MapContentSize(viewHandler, virtualView);
    }

    static void MapAdd(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (ContentOf(viewHandler) is not { } content) return;
        if (change.Child.Handler?.PlatformView?.View is not UIView child) return;

        if (change.Index >= 0 && change.Index <= content.Subviews.Length)
            content.InsertSubview(child, change.Index);
        else
            content.AddSubview(child);
    }

    static void MapRemove(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (change.Child.Handler?.PlatformView?.View is not UIView child) return;

        child.RemoveFromSuperview();
    }

    static void MapClear(IScrollViewerHandler viewHandler, IScrollViewer virtualView, object? args)
    {
        if (ContentOf(viewHandler) is not { } content) return;
        foreach (var sub in content.Subviews) sub.RemoveFromSuperview();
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

    static UIView? ContentOf(IScrollViewerHandler viewHandler)
        => viewHandler is ScrollViewerHandler self ? self._content : null;

    static double NaNToZero(double value) => double.IsNaN(value) ? 0d : value;
}
