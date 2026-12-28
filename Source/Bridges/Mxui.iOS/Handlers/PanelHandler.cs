using CoreAnimation;
using CoreGraphics;
using MicroSugar.Mxui.Apple;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using IPanelHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPanel, MicroSugar.Mxui.PlatformView<UIKit.UIView>>;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// 容器的 UIKit 实现。
///
/// Core 的 StackPanel / Panel 已经算好每个子视图的位置，平台侧只负责：
/// 1. 建一个可自由摆放的 UIView 容器；
/// 2. 按命令增删子视图；
/// 3. 把 SetFrame 落到 UIView.Frame。
/// </summary>
public class PanelHandler : ViewHandler<IPanel, PlatformView<UIView>>, IPanelHandler, IBackgroundSetter, IBorderSetter, IClipBoundsSetter
{
    public PanelHandler() : base(PanelMapper, PanelCommandMapper) { }

    /// <summary>
    /// 最近一次下发的 <see cref="IView.ClipToBounds"/>。初值 <c>null</c> = "还没应用过"。
    ///
    /// <para>
    /// <b>这里可空是必需的，不是洁癖</b>：UIKit 的 <c>UIView.ClipsToBounds</c>
    /// 默认是 <c>false</c>（不裁），而本框架的默认值是 <c>true</c>。
    /// 若字段初值写成 <c>true</c>，装配时送来的那次 <c>SetClipToBounds(true)</c> 会被
    /// "值没变、不必写"这条优化吃掉 —— <b>裁剪永远打不开</b>。
    /// 可空让"还没应用过"与"应用过且为 true"成为两个不同的状态。
    /// </para>
    /// </summary>
    bool? _clipToBounds;

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 UIKit 落地：<c>UIView.ClipsToBounds</c>，双向都支持。
    ///
    /// <para>
    /// 真正的落地与合成在 <see cref="ApplyClipsToBounds"/> —— 因为<b>还有第二个写入方</b>
    /// （圆角边框），两者必须合成一次写入。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        if (_clipToBounds == clipToBounds) return;
        _clipToBounds = clipToBounds;
        ApplyClipsToBounds();
    }

    /// <summary>
    /// 把"要不要裁"的两路输入合成<b>一次</b>写入 <c>UIView.ClipsToBounds</c>。
    ///
    /// <para>
    /// <b>为什么必须收成一个入口</b>：<c>UIView.ClipsToBounds</c> 背后就是
    /// <c>CALayer.MasksToBounds</c>，而边框那一路（<see cref="IBorderSetter.SetBorder"/>）
    /// 为了"别让子视图从圆角外面露出来"本来就在写它。两路各自直接写同一个原生属性 =
    /// <b>谁后写谁生效</b>：<c>ClipToBounds = false</c> 之后再走一次边框映射会把裁剪又打开，
    /// 反过来圆角会被关掉。合成之后关系是<b>或</b> —— 只要"用户要裁"或"有圆角需要裁"
    /// 其中之一成立就裁，两边都不成立才不裁。
    /// </para>
    ///
    /// <para>
    /// 这与本仓另一处同型缺陷是同一个教训（GTK3 的 <c>ButtonHandler</c>：
    /// <c>WidthRequest</c> 被两个映射各写一次、单位不一致，实测排布错位）——
    /// <b>给一个平台上换算/开关类的原生属性加第二个写入方时，先找齐已有的写入方。</b>
    /// </para>
    /// </summary>
    void ApplyClipsToBounds()
    {
        if (PlatformView?.View is not { } view) return;
        view.ClipsToBounds = (_clipToBounds ?? true) || HasRoundedCorners();
    }

    /// <summary>四角有任一非零半径 —— 有圆角就必须裁，否则子视图会从圆角外面露出来。</summary>
    bool HasRoundedCorners() =>
        _cornerRadius.TopLeft > 0d || _cornerRadius.TopRight > 0d
        || _cornerRadius.BottomRight > 0d || _cornerRadius.BottomLeft > 0d;

    // 背景子层。由 Handler 持有 —— 它必须能随 Brush 变化被换掉、被摘掉。
    // 声明成 CALayer 而不是 CAGradientLayer：它按形态是 CAGradientLayer（渐变）
    // 或普通 CALayer（贴图），由 EnsureGradientLayer / EnsureImageLayer 保证与当前形态匹配。
    CALayer? _fillLayer;
    LinearGradientBrush? _linearGradient;

    // 最近一次下发的边框。UIKit 的边框是"写 layer 属性"而不是"画上去"，
    // 所以严格说不需要缓存来重算；但"是否要接管圆角裁剪"取决于
    // "有边框且带圆角"这个组合，而它得在 SetFrame 改尺寸时重新判断一次
    //（因为子视图的裁剪行为跟圆角相关），所以留一份。
    Thickness _borderThickness = Thickness.Zero;
    CornerRadius _cornerRadius = CornerRadius.Zero;
    bool _hasBorder;

    /// <summary>
    /// <see cref="IView.Background"/> 的 UIKit 落地：纯色写 <c>UIView.BackgroundColor</c>，
    /// 渐变与贴图各挂一个背景子层。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>BackgroundColor</c>。</item>
    /// <item><see cref="LinearGradientBrush"/> —— <c>CAGradientLayer</c>，插在
    /// <c>Layer</c> 的最底层，按视图尺寸重算轴以匹配像素空间。</item>
    /// <item><see cref="RadialGradientBrush"/> —— 同一个 <c>CAGradientLayer</c>，
    /// 把 <c>LayerType</c> 切成 <c>CAGradientLayerType.Radial</c>。
    /// 圆心与半径精确，但 Apple 只认<b>正圆</b>（椭圆的两轴半径会被收敛到较大那份），
    /// 且<b>焦点（<c>Origin</c>）在本平台被丢弃</b> —— 见 <see cref="GradientLayers"/> 的注释。</item>
    /// <item><see cref="ImageBrush"/> —— 普通 <c>CALayer</c> 的 <c>Contents</c>，
    /// 几何交给 <c>ContentsGravity</c>。<b>同样是零换算的一条路</b>：
    /// 四个 gravity 取值与四种 <see cref="ImageStretch"/> 逐条同构，
    /// <see cref="ImageProjection"/> 在本平台用不上（与 WinUI / CSS 的情形一样）。
    /// ⚠️ 前提是 <c>ContentsScale = 1</c>，理由见 <see cref="ImageLayers"/> 的注释 ——
    /// 那一行决定 <see cref="ImageStretch.None"/> 到底是不是"1 图像像素 = 1 逻辑点"。</item>
    /// <item>其余形态 —— <b>降级为不干预</b>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>渐变与贴图时为什么都把底色设成 nil</b>：与 CSS 那三个平台的
    /// <c>background-color: transparent</c> 同义 —— 让带 alpha 的色标与<b>下层</b>混色。
    /// 贴图同理：它可能带 alpha，也可能因为 Uniform 而留白，两者都该露出下层。
    /// 注意是 <c>nil</c> 而不是 <c>UIColor.Clear</c>："我不管"与"我要透明"是两回事。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } view) return;

        if (brush is LinearGradientBrush gradient)
        {
            view.BackgroundColor = null;
            _linearGradient = GradientLayers.Apply(EnsureGradientLayer(view), gradient, view.Bounds);
            return;
        }

        if (brush is RadialGradientBrush radial)
        {
            // 同一个渐变子层，只是切成径向模式（LayerType 决定）。
            // 底色同样设 nil，理由与线性那条路一致。
            view.BackgroundColor = null;
            _linearGradient = null;
            ApplyGradient(EnsureGradientLayer(view), radial);
            return;
        }

        if (brush is ImageBrush image)
        {
            // 底色同样设 nil，理由与渐变一致：贴图可能带 alpha（要跟下层混色），
            // 也可能因为 Uniform 而留白（留白处该露出下层，而不是跟视图自己的底色叠）。
            view.BackgroundColor = null;

            // 解码失败时 ImageLayers.Apply 不抛异常，只让子层保持空白 ——
            // 与"认不出的形态降级为不干预"是同一种失败观：画不出来，但不打断。
            _linearGradient = null;
            ImageLayers.Apply(EnsureImageLayer(view), image);
            return;
        }

        // 纯色 / 不干预 / 认不出的形态：撤下背景子层，交回原生属性。
        // 后两者收敛到同一个动作：交还给系统默认 —— 它们在这里没有任何行为差别
        // （见 BrushExtensions.TryGetSolid）。
        RemoveFillLayer();

        view.BackgroundColor = brush.TryGetSolid(out var c)
            ? UIColor.FromRGBA(c.R, c.G, c.B, c.A)
            : null;
    }

    /// <summary>
    /// 保证当前背景子层是一个 <c>CAGradientLayer</c>（渐变形态）。
    /// 已经是就复用（连续两次设渐变不该重建图层 —— 白白的分配，也会丢掉图层的隐式动画状态）。
    /// </summary>
    CAGradientLayer EnsureGradientLayer(UIView view)
        => _fillLayer as CAGradientLayer ?? (CAGradientLayer)AttachFillLayer(view, new CAGradientLayer());

    /// <summary>
    /// 保证当前背景子层是一个普通 <c>CALayer</c>（贴图形态）。
    ///
    /// <para>
    /// <b>为什么两种形态要换层而不是共用一个</b>：<c>CAGradientLayer</c> 虽然也是
    /// <c>CALayer</c> 的子类，但它的绘制由 <c>Colors</c>/<c>Locations</c>/<c>StartPoint</c>/<c>EndPoint</c>
    /// 驱动，与继承来的 <c>Contents</c> 是两套互斥的内容来源，同时设上行为无定义。
    /// </para>
    /// </summary>
    CALayer EnsureImageLayer(UIView view)
        => _fillLayer is { } existing && existing is not CAGradientLayer
            ? existing
            : AttachFillLayer(view, new CALayer());

    /// <summary>
    /// 把子层换成 <paramref name="layer"/> 并插到最底层。
    ///
    /// <para>
    /// <b>为什么这里必须显式给尺寸</b>：与视图同尺寸。后续的尺寸同步走 Core 的 SetFrame 通路
    /// （见 <see cref="MapSetFrame"/>）—— iOS 这边<b>没有</b> autoresizingMask 可用：
    /// .NET 的 iOS 绑定里 <c>CALayer.AutoresizingMask</c> 根本不存在
    /// （它只在 macOS 绑定里有），编译期就会报 CS0117。
    /// 所以显式同步不是"两道保险"，而是唯一的一条路。
    /// </para>
    ///
    /// <para>
    /// 索引 0 = 最底层：在视图自身底色之上、在所有子视图的图层之下，正是"背景"的位置。
    /// 圆角裁剪由宿主图层的 <c>MasksToBounds</c> 负责，它会一并作用于本子层 ——
    /// 所以"贴图 + 圆角"不需要额外处理（贴图<b>自身</b>的溢出裁剪是子层自己的事，
    /// 见 <see cref="ImageLayers"/> 里关于 <c>MasksToBounds</c> 的说明）。
    /// </para>
    /// </summary>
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

    /// <summary>
    /// 摘掉背景子层（渐变或贴图都走这里）。纯色 / 不干预 / 认不出的形态都收敛到这一步。
    /// </summary>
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
    /// <see cref="IBorder.BorderBrush"/> 的 UIKit 落地：直接写 <c>CALayer</c> 的
    /// <c>BorderWidth</c> / <c>BorderColor</c> / <c>CornerRadius</c>。
    ///
    /// <para>
    /// <b>这是唯一一个"原生就有完整圆角边框能力"的平台</b>：
    /// UIKit 的 CALayer 自带边框与圆角，不需要任何自绘 ——
    /// 与 WinForms（连边框属性都没有，只能全程自绘）是两个极端。
    /// </para>
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>BorderColor</c>。</item>
    /// <item><see cref="LinearGradientBrush"/> —— <b>降级为不画边框</b>。
    /// CALayer 的 <c>BorderColor</c> 只收单色，要渐变边框得再加一个 <c>CAGradientLayer</c>
    /// 并用 mask 挖空中间，属于"另一套机制"；在本框架其它平台尚无对照实现之前
    /// 不单方面扩展语义（与 WinForms / Android 的处置一致）。</item>
    /// <item><c>null</c>（不画）—— <c>BorderWidth = 0</c>，交还平台外观。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>四边不等宽的降级</b>：CALayer 只有<b>一根统一边框</b>，没有逐边宽度。
    /// 所以 <see cref="Thickness"/> 的四个值里取<b>最大值</b>当统一线宽 ——
    /// 这与 WinForms"不等宽 + 圆角时取最大线宽"是同一条降级策略：
    /// 宁可四边等宽，也不要为了表达一边而放弃整个边框。
    /// </para>
    ///
    /// <para>
    /// <b>逐角圆角的降级</b>：<c>CALayer.CornerRadius</c> 只有一个值，
    /// 要在 iOS 11+ 才能真正逐角，得配合 <c>MaskedCorners</c>（<c>CACornerMask</c>）
    /// 表达"哪几个角有效"，而它<b>不能表达四角各不相同的半径</b> ——
    /// 那是 CoreGraphics 的 <c>CGPath</c> + <c>Layer.Mask</c> 才能做的事。
    /// 所以这里取四角<b>最大值</b>当统一半径：圆角是外观的"整体性格"，
    /// 取最大值比取最小值在视觉上更接近原意（不会把明显的圆角吃掉）。
    /// </para>
    /// </summary>
    void IBorderSetter.SetBorder(Thickness thickness, Brush? brush, CornerRadius cornerRadius)
    {
        if (PlatformView?.View is not { } view) return;

        _borderThickness = thickness;
        _cornerRadius = cornerRadius;

        double width = Math.Max(
            Math.Max(thickness.Left, thickness.Top),
            Math.Max(thickness.Right, thickness.Bottom));
        double radius = Math.Max(
            Math.Max(cornerRadius.TopLeft, cornerRadius.TopRight),
            Math.Max(cornerRadius.BottomRight, cornerRadius.BottomLeft));

        // 半径与线宽都要真的能画才认为"有边框"：零宽线画不出来。
        _hasBorder = brush.TryGetSolid(out var c) && width > 0d;

        if (view.Layer is not { } layer) return;

        layer.BorderWidth = _hasBorder ? (nfloat)width : 0f;
        layer.CornerRadius = (nfloat)radius;

        if (!_hasBorder)
        {
            // 撤下描边。CornerRadius 单独留着 —— 它也可能被"只有圆角、没有边框"
            // 这个用法需要（例如一个圆角纯色面板），何况半径不设时本来就该是 0。
            layer.BorderColor = null;

            // 撤下描边之后裁剪条件变了（可能只剩 ClipToBounds 这一路，也可能圆角还在），
            // 必须重算一次。这里原来直接 return —— 于是"只有圆角、没有边框"的容器
            // 从来没被裁过（子视图会从圆角外面露出来）。统一走 ApplyClipsToBounds 顺带修掉。
            ApplyClipsToBounds();
            return;
        }

        // UIColor 的 CGColor：与 macOS 那边一样走 UIColor 过渡，
        // 避免直接构造 CGColor 带来的 SDK 版本差异。
        layer.BorderColor = UIColor.FromRGBA(c.R, c.G, c.B, c.A).CGColor;

        // 圆角要真的把子视图裁掉才算"圆角容器"—— 否则子视图会从圆角外露出来。
        // 这与 CSS 平台需要 overflow: hidden 是同一件事；iOS 上就是 ClipsToBounds（背后是 MasksToBounds）。
        //
        // ⚠️ 不要在这里直接写 layer.MasksToBounds —— 那会与 IClipBoundsSetter 那一路
        // 争抢同一个原生属性（谁后写谁生效）。统一由 ApplyClipsToBounds 合成一次写入，
        // 它把"用户要裁"与"有圆角要裁"两路取或。理由见该方法的注释。
        ApplyClipsToBounds();
    }

    /// <summary>
    /// 容器的属性映射。
    ///
    /// <para>
    /// <see cref="IBorder"/> 的三个键注册在这里（而不是全局 <c>ViewMapper</c>）：
    /// 边框只对"容器"这一类视图有意义，而 <c>ViewMapper</c> 是八个平台所有 handler
    /// 共享的上游 —— 往那里加键会让窗口、按钮等全部无条件生效。
    /// 契约测试把 <c>ViewMapper</c> 的键空间锁成恰好 <c>{ Background }</c> 就是为了拦这个。
    /// 三个键都指向 <see cref="MapBorder"/>，理由见 <see cref="IBorderSetter.SetBorder"/>。
    /// </para>
    /// </summary>
    public static IPropertyMapper<IPanel, IPanelHandler> PanelMapper = new PropertyMapper<IPanel, IPanelHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IView.Width)] = MapWidth,
        [nameof(IView.Height)] = MapHeight,
        [nameof(IBorder.BorderThickness)] = MapBorder,
        [nameof(IBorder.BorderBrush)] = MapBorder,
        [nameof(IBorder.CornerRadius)] = MapBorder,
    };

    /// <summary>
    /// 把当前三个边框值一次性转交给平台侧。
    ///
    /// 从 <c>virtualView</c> 重新取值（而不是读 handler 上的字段）：本函数被三个键
    /// 各自触发，任意一个变化时都要拿到"这一刻"的三个值，从视图上读是唯一能保证
    /// 三者同源的来源。非 <see cref="IBorder"/> 的容器跳过 —— 可降级能力的正常路径。
    /// </summary>
    static void MapBorder(IPanelHandler viewHandler, IPanel virtualView)
    {
        if (viewHandler is not IBorderSetter setter) return;
        if (virtualView is not IBorder border) return;

        // 负值按 0 处理 —— "画一根负宽的线"在 CALayer 是未定义行为（见 IBorderSetter 的契约）。
        setter.SetBorder(Clamp(border.BorderThickness), border.BorderBrush, Clamp(border.CornerRadius));
    }

    static Thickness Clamp(Thickness t) => new(
        Math.Max(0d, t.Left), Math.Max(0d, t.Top),
        Math.Max(0d, t.Right), Math.Max(0d, t.Bottom));

    static CornerRadius Clamp(CornerRadius c) => new(
        Math.Max(0d, c.TopLeft), Math.Max(0d, c.TopRight),
        Math.Max(0d, c.BottomRight), Math.Max(0d, c.BottomLeft));

    public static ICommandMapper<IPanel, IPanelHandler> PanelCommandMapper = new CommandMapper<IPanel, IPanelHandler>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.Add] = MapAdd,
        [LayoutCommands.Insert] = MapAdd,
        [LayoutCommands.Remove] = MapRemove,
        [LayoutCommands.Clear] = MapClear,
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<UIView> CreatePlatformElement()
    {
        var view = new MxuiUIView();
        return new PlatformView<UIView>(view, view.Handle.Handle, view.Dispose);
    }

    protected override void ConnectHandler(IPanel virtualView, PlatformView<UIView> platformView)
    {
        if (platformView.View is MxuiUIView mv)
        {
            mv.Handler = new(this);
        }
    }

    protected override void DisconnectHandler(IPanel virtualView, PlatformView<UIView> platformView)
    {
        if (platformView.View is MxuiUIView mv)
        {
            mv.Handler = null;
        }

        // 先摘背景子层：它是由 Handler 创建、挂在平台视图上的，视图被回收前不摘掉会留下悬挂引用。
        RemoveFillLayer();

        // 撤下边框状态：视图可能被复用，留着 MasksToBounds / BorderWidth
        // 会让下一轮使用者继承上一轮的圆角裁剪。
        _hasBorder = false;
        _borderThickness = Thickness.Zero;
        _cornerRadius = CornerRadius.Zero;

        // 裁剪开关一并归零：可空字段回到"还没应用过"，下次连接时那个默认的 true
        // 才会被真的写下去（视图会被复用，原生值仍是上一轮的）。
        _clipToBounds = null;

        if (platformView.View is { } host)
        {
            if (host.Layer is { } layer)
            {
                layer.BorderWidth = 0f;
                layer.BorderColor = null;
                layer.CornerRadius = 0f;
            }

            // 裁剪走视图属性复位，与 SetClipToBounds 那一路同源
            //（ClipsToBounds 背后就是 layer.MasksToBounds，这里不再去写 layer，
            //  免得同一个原生属性又长出第二个写入方）。
            host.ClipsToBounds = false;

            if (host.Subviews is UIView[] subs)
            {
                foreach (var sub in subs) sub.RemoveFromSuperview();
            }
        }
    }

    static void MapWidth(IPanelHandler viewHandler, IPanel virtualView)
    {
        var view = viewHandler.PlatformView?.View;
        if (view is null || virtualView is null) return;
        nfloat w = (nfloat)virtualView.Width;
        var frame = view.Frame;
        if (frame.Width != w) view.Frame = new CGRect(frame.X, frame.Y, w, frame.Height);
        if (viewHandler is PanelHandler handler) handler.SyncFillLayerFrame(view);
    }

    static void MapHeight(IPanelHandler viewHandler, IPanel virtualView)
    {
        var view = viewHandler.PlatformView?.View;
        if (view is null || virtualView is null) return;
        nfloat h = (nfloat)virtualView.Height;
        var frame = view.Frame;
        if (frame.Height != h) view.Frame = new CGRect(frame.X, frame.Y, frame.Width, h);
        if (viewHandler is PanelHandler handler) handler.SyncFillLayerFrame(view);
    }

    /// <summary>
    /// 挂载子视图，并落到 Core 指定的位置。
    ///
    /// <para>
    /// UIKit 的 <c>Subviews</c> 数组<b>索引小的画在下面</b>（索引 0 是最底层），
    /// 与 Core "列表前面的在下层"一致，所以直接 <c>InsertSubview(child, index)</c>。
    /// </para>
    ///
    /// <para>
    /// 越界时退回 <c>AddSubview</c>：UIKit 对越界索引的行为是"插到最底层"（不抛异常但语义意外），
    /// 显式退回追加更符合"Core 与平台索引短暂不一致时按追加处理"的一致策略。
    /// </para>
    /// </summary>
    static void MapAdd(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var container = viewHandler.PlatformView?.View;
        if (container is null) return;
        if (change.Child.Handler?.PlatformView?.View is not UIView childView) return;

        if (change.Index >= 0 && change.Index <= container.Subviews.Length)
            container.InsertSubview(childView, change.Index);
        else
            container.AddSubview(childView);
    }

    static void MapRemove(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (change.Child.Handler?.PlatformView?.View is not UIView childView) return;
        if (childView.Superview != viewHandler.PlatformView?.View) return;

        childView.RemoveFromSuperview();
    }

    static void MapClear(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        var container = viewHandler.PlatformView?.View;
        if (container is null) return;

        if (container.Subviews is UIView[] subs)
        {
            foreach (var sub in subs) sub.RemoveFromSuperview();
        }
    }

    internal void SyncFillLayerFrame(UIView view)
    {
        if (_fillLayer is { } layer)
            AppleLinearGradientLayer.SetFrame(layer, view.Bounds, _linearGradient);
    }

    static void MapSetFrame(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not Rect rect) return;
        var view = viewHandler.PlatformView?.View;
        if (view is null) return;

        var frame = new CGRect(rect.X, rect.Y, rect.Width, rect.Height);
        if (view.Frame != frame) view.Frame = frame;

        if (viewHandler is PanelHandler handler) handler.SyncFillLayerFrame(view);
    }


/// <summary>
/// UIView 子类：承载触摸事件上报到 Core。
///
/// <para>
/// <b>iOS 无光标</b>：触摸设备没有鼠标光标，因此本平台<b>不</b>实现
/// <see cref="ICursorSetter"/>，<see cref="IView.Cursor"/> 在本平台静默降级。
/// </para>
/// </summary>
internal sealed class MxuiUIView : UIView
{
    internal WeakReference<PanelHandler>? Handler { get; set; }
    private PanelHandler? Target => Handler?.TryGetTarget(out var handler) == true ? handler : null;
    private IPointerTarget? Owner => Target?.VirtualView as IPointerTarget;

    /// <summary>
    /// 手势事件宿主。<see cref="IGestureTarget"/> 由 Core 侧视图实现，
    /// 在 Connect/Disconnect 时绑定/解绑。为 null 时所有手势回调静默短路。
    /// </summary>
    private IGestureTarget? GestureOwner => Target?.VirtualView as IGestureTarget;

    // 弧度→度。UIRotationGestureRecognizer.Rotation 以弧度为单位，而
    // GestureEventArgs.Rotation 的语义是"度"（与 IGestureTarget 文档一致）。
    const double Rad2Deg = 180.0 / Math.PI;


    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        Target?.SyncFillLayerFrame(this);
    }

    public MxuiUIView()
    {
        SetupGestureRecognizers();
    }

    /// <summary>
    /// 挂上 iOS 原生手势识别器，把已合成的手势转述给 <see cref="GestureOwner"/>。
    ///
    /// <para>
    /// <b>为什么在构造里一次性挂齐</b>：UIView 可能被复用（池化），手势识别器跟着
    /// 视图走、不跟 virtualView 走 —— 每次连接只是把 <see cref="GestureOwner"/>
    /// 指向新的 IGestureTarget，识别器本身不必反复增删（增删反而会丢掉"两指已按下"
    /// 这类进行中状态）。解绑时把 GestureOwner 置 null 即可让回调静默短路。
    /// </para>
    /// </summary>
    void SetupGestureRecognizers()
    {
        AddGestureRecognizer(new UIPinchGestureRecognizer(static gesture =>
            (gesture.View as MxuiUIView)?.OnPinch(gesture)) { Delegate = GestureDelegate.Instance });
        AddGestureRecognizer(new UIRotationGestureRecognizer(static gesture =>
            (gesture.View as MxuiUIView)?.OnRotate(gesture)) { Delegate = GestureDelegate.Instance });
        AddGestureRecognizer(new UIPanGestureRecognizer(static gesture =>
            (gesture.View as MxuiUIView)?.OnPan(gesture)) { Delegate = GestureDelegate.Instance });
        AddGestureRecognizer(new UILongPressGestureRecognizer(static gesture =>
            (gesture.View as MxuiUIView)?.OnLongPress(gesture)) { Delegate = GestureDelegate.Instance });
    }

    // UIKit's managed delegate property pins its value. A stateless delegate
    // can be shared without retaining the recognizer's owning view.
    private sealed class GestureDelegate : UIGestureRecognizerDelegate
    {
        internal static readonly GestureDelegate Instance = new();

        public override bool ShouldBegin(UIGestureRecognizer recognizer)
            => recognizer.View is MxuiUIView { GestureOwner: not null };

        // Nested scroll views must keep receiving their native pan.
        public override bool ShouldRecognizeSimultaneously(UIGestureRecognizer gestureRecognizer,
            UIGestureRecognizer otherGestureRecognizer) => true;
    }

    void OnPinch(UIPinchGestureRecognizer g)
    {
        // Began + Changed 都报：Began 携带初始 Scale 让订阅方拿到"手势开始"边界，
        // Changed 持续输出因子。Ended/Cancelled 不报 —— Scale 在结束态无意义。
        if (g.State != UIGestureRecognizerState.Began && g.State != UIGestureRecognizerState.Changed) return;

        var loc = g.LocationInView(this);
        var pinchPhase = g.State == UIGestureRecognizerState.Began ? GesturePhase.Began : GesturePhase.Changed;
        MxuiApplication.SharedApplication.PointerState.UpdateFromGestureEvent(
            GestureType.Pinch, pinchPhase, scale: (double)g.Scale, deltaX: (double)loc.X, deltaY: (double)loc.Y);
        GestureOwner?.OnPinch(new GestureEventArgs
        {
            Scale = (double)g.Scale,
            X = (double)loc.X,
            Y = (double)loc.Y,
            NativeEvent = g,
        });
    }

    void OnRotate(UIRotationGestureRecognizer g)
    {
        if (g.State != UIGestureRecognizerState.Began && g.State != UIGestureRecognizerState.Changed) return;

        var loc = g.LocationInView(this);
        var rotatePhase = g.State == UIGestureRecognizerState.Began ? GesturePhase.Began : GesturePhase.Changed;
        MxuiApplication.SharedApplication.PointerState.UpdateFromGestureEvent(
            GestureType.Rotate, rotatePhase, rotation: (double)g.Rotation * Rad2Deg, deltaX: (double)loc.X, deltaY: (double)loc.Y);
        GestureOwner?.OnRotate(new GestureEventArgs
        {
            // iOS 给的是弧度，GestureEventArgs.Rotation 语义是"度" —— 单位换算在这里做，
            // 与 IGestureTarget 文档"旋转角度（度）"一致。
            Rotation = (double)g.Rotation * Rad2Deg,
            X = (double)loc.X,
            Y = (double)loc.Y,
            NativeEvent = g,
        });
    }

    void OnPan(UIPanGestureRecognizer g)
    {
        if (g.State != UIGestureRecognizerState.Began && g.State != UIGestureRecognizerState.Changed) return;

        // TranslationInView 返回累积位移，调用 SetTranslation(Zero) 重置后
        // 下次调用返回的就是增量 —— 标准 iOS pan 增量模式。
        
        var delta = g.TranslationInView(this);
        g.SetTranslation(CGPoint.Empty, this);
        var panPhase = g.State == UIGestureRecognizerState.Began ? GesturePhase.Began : GesturePhase.Changed;
        MxuiApplication.SharedApplication.PointerState.UpdateFromGestureEvent(
            GestureType.Pan, panPhase, deltaX: (double)delta.X, deltaY: (double)delta.Y);
        GestureOwner?.OnPan(new GestureEventArgs
        {
            DeltaX = (double)delta.X,
            DeltaY = (double)delta.Y,
            NativeEvent = g,
        });
    }

    void OnLongPress(UILongPressGestureRecognizer g)
    {
        // 只在 Began 触发一次 —— LongPress 在手指按住期间会反复进 Changed，
        // 重复上报"长按开始"对订阅方无意义（与 Pointer 的 Pressed/Released 不同）。
        if (g.State != UIGestureRecognizerState.Began) return;

        var loc = g.LocationInView(this);
        MxuiApplication.SharedApplication.PointerState.UpdateFromGestureEvent(
            GestureType.LongPress, GesturePhase.Began, deltaX: (double)loc.X, deltaY: (double)loc.Y);
        GestureOwner?.OnLongPress(new GestureEventArgs
        {
            X = (double)loc.X,
            Y = (double)loc.Y,
            NativeEvent = g,
        });
    }

    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        base.TouchesBegan(touches, evt);
        if (Owner is not { } owner) return;
        foreach (var t in touches.OfType<UITouch>())
        {
            var args = MakeArgs(t, PointerPhase.Pressed);
            MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
            owner.OnPointerPressed(args);
        }
    }

    public override void TouchesMoved(NSSet touches, UIEvent? evt)
    {
        base.TouchesMoved(touches, evt);
        if (Owner is not { } owner) return;
        foreach (var t in touches.OfType<UITouch>())
        {
            var args = MakeArgs(t, PointerPhase.Moved);
            MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
            owner.OnPointerMoved(args);
        }
    }

    public override void TouchesEnded(NSSet touches, UIEvent? evt)
    {
        base.TouchesEnded(touches, evt);
        if (Owner is not { } owner) return;
        foreach (var t in touches.OfType<UITouch>())
        {
            var args = MakeArgs(t, PointerPhase.Released);
            MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
            owner.OnPointerReleased(args);
        }
    }

    public override void TouchesCancelled(NSSet touches, UIEvent? evt)
    {
        base.TouchesCancelled(touches, evt);
        if (Owner is not { } owner) return;
        foreach (var t in touches.OfType<UITouch>())
        {
            var args = MakeArgs(t, PointerPhase.Cancelled);
            MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
            owner.OnPointerCancelled(args);
        }
    }

    PointerEventArgs MakeArgs(UITouch touch, PointerPhase phase)
    {
        var p = touch.LocationInView(this);
        return new PointerEventArgs(phase, PointerDeviceType.Touch)
        {
            X = p.X,
            Y = p.Y,
            PointerId = (int)touch.Handle,
            Pressure = touch.MaximumPossibleForce > 0 ? (double?)(touch.Force / touch.MaximumPossibleForce) : null,
            ContactWidth = touch.MajorRadius > 0 ? (double?)(touch.MajorRadius * 2) : null,
            ContactHeight = touch.MajorRadius > 0 ? (double?)(touch.MajorRadius * 2) : null,
        };
    }
}
}
