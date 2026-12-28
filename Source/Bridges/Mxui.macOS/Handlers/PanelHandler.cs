using System.Runtime.InteropServices;
using AppKit;
using CoreAnimation;
using MicroSugar.Mxui.Apple;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using IPanelHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPanel, MicroSugar.Mxui.PlatformView<AppKit.NSView>>;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// 容器的 AppKit 实现。
///
/// 注意这里<b>不实现任何布局规则</b>：Core 的 StackPanel / Panel 已经算好了每个子视图的位置，
/// 平台侧只做三件事 —— 建一个能自由摆放的容器、按命令增删子视图、把 Frame 落下去。
/// 所以 <c>StackPanel</c> 和 <c>Panel</c> 共用同一个 Handler。
/// </summary>
public class PanelHandler : ViewHandler<IPanel, PlatformView<NSView>>, IPanelHandler, IBackgroundSetter, IBorderSetter, IClipBoundsSetter, ICursorSetter, IPointerLocker
{
    public PanelHandler() : base(PanelMapper, PanelCommandMapper) { }

    /// <summary>
    /// 最近一次下发的 <see cref="IView.ClipToBounds"/>。初值 <c>null</c> = "还没应用过"。
    ///
    /// <para>
    /// <b>这里可空是必需的</b>，而且 macOS 是八平台里<b>最刁钻</b>的一个：
    /// <c>NSView.ClipsToBounds</c> 的默认值<b>按链接的 SDK 分</b> ——
    /// 链 macOS 14 SDK 的默认 <c>false</c>（不裁）、链旧 SDK 的默认 <c>true</c>
    /// （Apple 发布说明原文）。本仓链的是新 SDK，所以落在"不裁"那一侧，
    /// 与框架默认值相反 ⇒ 装配时那次 <c>SetClipToBounds(true)</c> <b>必须真的写下去</b>。
    /// 字段初值若写成 <c>true</c>，那次写入会被"值没变"吃掉，裁剪永远打不开。
    /// </para>
    ///
    /// <para>
    /// 顺带一条结论：该属性<b>可用回 macOS 10.9</b>（Apple 发布说明），
    /// 所以设 <c>true</c> / <c>false</c> 都<b>不需要版本守卫</b> —— 也就是说下面
    /// 不必写 <c>if (OperatingSystem.IsMacOSVersionAtLeast(14))</c> 这类判断。
    /// </para>
    /// </summary>
    bool? _clipToBounds;

    // 最近一次下发的光标形状。macOS 用 NSCursor 直接设置。
    CursorShape? _cursor;

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 AppKit 落地：<c>NSView.ClipsToBounds</c>，双向都支持。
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
    /// <see cref="IView.Cursor"/> 的 AppKit 落地：<see cref="NSCursor"/>。
    ///
    /// <para>
    /// 常用形状由 NSCursor 映射；等待、四向移动、帮助和上箭头采用近似形状。
    /// </para>
    ///
    /// <para>
    /// <b>为什么直接 Set 而不是 Push/Pop</b>：Push/Pop 是用于临时改变光标的栈式 API
    /// （如拖拽时显示抓取光标），而本属性是"持久的光标意图"，用 Set 直接覆盖当前光标
    /// 更符合语义。视图离开时 AppKit 会自动恢复。
    /// </para>
    /// </summary>
    void ICursorSetter.SetCursor(CursorShape shape)
    {
        if (_cursor == shape) return;
        _cursor = shape;
        MapCursor(shape)?.Set();
    }

    // Standard hidden cursor: a transparent 1x1 image cursor.
    static readonly Lazy<NSCursor> s_blankCursor = new(static () => new NSCursor(new NSImage(new CoreGraphics.CGSize(1, 1)), new CoreGraphics.CGPoint(0, 0)));

    /// <summary>把 <see cref="CursorShape"/> 映射成 <see cref="NSCursor"/>。</summary>
    internal static NSCursor? MapCursor(CursorShape shape) => shape switch
    {
        CursorShape.Default => NSCursor.ArrowCursor,
        CursorShape.Arrow => NSCursor.ArrowCursor,
        CursorShape.IBeam => NSCursor.IBeamCursor,
        CursorShape.Wait => NSCursor.OperationNotAllowedCursor, // macOS 没有 wait cursor，用禁止代替
        CursorShape.Cross => NSCursor.CrosshairCursor,
        CursorShape.SizeUpDown => NSCursor.ResizeUpDownCursor,
        CursorShape.SizeLeftRight => NSCursor.ResizeLeftRightCursor,
        CursorShape.SizeNorthWestSouthEast => MacResizeCursors.Diagonal(true),
        CursorShape.SizeNorthEastSouthWest => MacResizeCursors.Diagonal(false),
        CursorShape.SizeAll => NSCursor.ClosedHandCursor, // macOS 没有 all-direction resize，用抓取手
        CursorShape.No => NSCursor.OperationNotAllowedCursor,
        CursorShape.Hand => NSCursor.PointingHandCursor,
        CursorShape.Help => NSCursor.ArrowCursor,
        CursorShape.UpArrow => NSCursor.ArrowCursor, // macOS 没有 up-arrow，用箭头
        CursorShape.None => s_blankCursor.Value, // 透明 1×1 光标：只在本视图上隐藏，离开后自动恢复
        _ => null,
    };

    // —— 指针锁定（IPointerLocker）——
    // macOS 用 CoreGraphics 的 C 函数落地： dissociate 鼠标与光标位置 + 隐藏光标，
    // 鼠标移动事件便持续流向当前视图，且系统光标不可见。状态由本字段单一表达。
    bool _isPointerLocked;
    public event EventHandler? PointerLockChanged;

    /// <summary>
    /// <see cref="IPointerLocker.IsPointerLocked"/> 的 AppKit 落地。
    /// 仅在 <see cref="IPointerLocker.LockPointer"/> 成功翻转状态后为 <c>true</c>。
    /// </summary>
    bool IPointerLocker.IsPointerLocked => _isPointerLocked;

    /// <summary>
    /// <see cref="IPointerLocker.LockPointer"/> 的 AppKit 落地：
    /// <c>CGAssociateMouseAndMouseCursorPosition(false)</c> 解除鼠标与光标的关联
    /// （此后鼠标移动作为纯增量事件流向当前视图，光标位置不再随之移动），
    /// <c>CGDisplayHideCursor</c> 隐藏系统光标。幂等：已锁定再调用不产生副作用。
    /// </summary>
    void IPointerLocker.LockPointer()
    {
        if (_isPointerLocked) return;
        CGAssociateMouseAndMouseCursorPosition(false);
        CGDisplayHideCursor(CGMainDisplayID());
        _isPointerLocked = true;
        PointerLockChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// <see cref="IPointerLocker.UnlockPointer"/> 的 AppKit 落地：
    /// 反向恢复 —— 重新关联鼠标与光标位置、显示系统光标。幂等：未锁定时为无操作。
    /// </summary>
    void IPointerLocker.UnlockPointer()
    {
        if (!_isPointerLocked) return;
        CGAssociateMouseAndMouseCursorPosition(true);
        CGDisplayShowCursor(CGMainDisplayID());
        _isPointerLocked = false;
        PointerLockChanged?.Invoke(this, EventArgs.Empty);
    }

    // —— 全局指针监控 ——
    // 本 Handler **不再**实现轮询（旧的 IPointerPoller 已退役）。
    // 读"指针此刻在屏幕哪儿、按着什么键"是操作系统级事实，与有没有视图无关，
    // 挂在视图 Handler 上等于"读全局事实要先找个视图借道"——
    // 现在它走应用级平台服务通道：Mxui.macOS/PointerMonitorProvider.cs，
    // 由宿主用 .UsePointerMonitor<PointerMonitorProvider>() 注册。
    // 本 Handler 只负责"事件通道"：指针事件到达时喂 PointerStateService（视图本地坐标）。
    // 位域 → Mxui 值对象的映射两处共用 NseventPointerMapping（见该类的注释）。

    // —— CoreGraphics P/Invoke ——
    // 这些 C 函数没有等价的托管绑定，必须直接 P/Invoke CoreGraphics 框架。
    // connected=false 解除鼠标与光标的位置关联；=true 恢复。
    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    static extern nint CGAssociateMouseAndMouseCursorPosition(bool connected);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    static extern void CGDisplayHideCursor(nint displayId);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    static extern void CGDisplayShowCursor(nint displayId);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    static extern nint CGMainDisplayID();

    /// <summary>
    /// 把"要不要裁"的两路输入合成<b>一次</b>写入。
    ///
    /// <para>
    /// <b>为什么必须收成一个入口</b>：与 iOS 同源 —— 边框那一路为了"别让子视图从圆角外面
    /// 露出来"本来就在写 <c>CALayer.MasksToBounds</c>，两路各自直接写同一个原生属性就是
    /// <b>谁后写谁生效</b>。<b>或</b>的关系：只要"用户要裁"或"有圆角需要裁"成立就裁。
    /// </para>
    ///
    /// <para>
    /// <b>为什么两处都写（视图属性 + 图层属性）</b>：AppKit 的 layer 是<b>按需创建</b>的
    /// （<c>WantsLayer</c>，见 <see cref="IBorderSetter.SetBorder"/>），没有边框/圆角/底色的
    /// 容器<b>根本没有 layer</b>，那时只有视图属性可写。有 layer 时两个都写 ——
    /// 圆角裁剪是靠 layer 生效的，只设视图属性未必能把子视图裁到圆角形状里。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>未真机验证</b>：本机没有 Mac，这里只有"绑定里 <c>NSView.ClipsToBounds</c> 存在"
    /// + Apple 发布说明两条依据。特别是<b>非 layer-backed 视图上 <c>ClipsToBounds</c>
    /// 是否真的生效</b>这一条没有实证 —— 若真机发现"设了没反应"，
    /// 出路是在这里按需 <c>WantsLayer = true</c>（代价是每个容器多一层图层）。
    /// </para>
    /// </summary>
    void ApplyClipsToBounds()
    {
        if (PlatformView?.View is not { } view) return;

        bool clip = (_clipToBounds ?? true) || HasRoundedCorners();
        view.ClipsToBounds = clip;
        if (view.Layer is { } layer) layer.MasksToBounds = clip;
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

    // 最近一次下发的边框。AppKit 的边框与 UIKit 一样是"写 layer 属性"，
    // 缓存它们是为了在 Disconnect 时如实还原（见 DisconnectHandler）。
    Thickness _borderThickness = Thickness.Zero;
    CornerRadius _cornerRadius = CornerRadius.Zero;
    bool _hasBorder;

    /// <summary>
    /// <see cref="IView.Background"/> 的 AppKit 落地。
    ///
    /// AppKit 与 UIKit 的关键差别：<c>NSView</c> <b>没有</b> <c>BackgroundColor</c> 属性
    /// （那是 UIKit 才有的）。平台上表达"这个视图自己有底色"的标准做法是
    /// <c>WantsLayer = true</c> + 给 layer 设 <c>BackgroundColor</c>。
    ///
    /// 这里选择 layer 而不是重写 drawRect：layer 方案不需要为每个容器生成了类，
    /// 也不会被 AppKit 的绘制周期打断，是 AppKit 下面向视图设底色的推荐路径 ——
    /// 渐变也因此走 <c>CAGradientLayer</c> 子层，而不是去 override <c>DrawRect</c> 用
    /// <c>NSGradient</c> 画（那要脱离 layer 体系，两条路各管一半反而更难维护）。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>layer.BackgroundColor</c>。</item>
    /// <item><see cref="LinearGradientBrush"/> —— <c>CAGradientLayer</c> 子层，插在索引 0。
    /// 色标保持相对坐标，按视图尺寸重算渐变轴以匹配像素空间。</item>
    /// <item><see cref="RadialGradientBrush"/> —— 同一个 <c>CAGradientLayer</c>，
    /// 把 <c>LayerType</c> 切成 <c>CAGradientLayerType.Radial</c>。
    /// 圆心与半径精确，但 Apple 只认<b>正圆</b>（椭圆的两轴半径会被收敛到较大那份），
    /// 且<b>焦点（<c>Origin</c>）在本平台被丢弃</b> —— 见 <see cref="GradientLayers"/> 的注释。</item>
    /// <item><see cref="ImageBrush"/> —— 普通 <c>CALayer</c> 的 <c>Contents</c>，
    /// 几何交给 <c>ContentsGravity</c>。<b>同样是零换算的一条路</b>：
    /// 四个 gravity 取值与四种 <see cref="ImageStretch"/> 逐条同构，
    /// <see cref="ImageProjection"/> 在本平台用不上（与 iOS / WinUI / CSS 的情形一样）。
    /// ⚠️ 前提是 <c>ContentsScale = 1</c>，理由见 <see cref="ImageLayers"/> 的注释。</item>
    /// <item>其余形态 —— <b>降级为不干预</b>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>渐变与贴图时为什么都把 layer 底色清成 nil</b>：与 CSS 平台的
    /// <c>background-color: transparent</c> 同义 —— 让带 alpha 的色标与<b>下层</b>
    /// （窗口背景）混色，而不是跟视图自己的底色混。贴图同理（可能带 alpha，也可能因 Uniform 留白）。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } view) return;

        if (brush is LinearGradientBrush gradient)
        {
            // 先确保有 layer：WantsLayer = true 之后 Layer 才会被创建。
            view.WantsLayer = true;
            if (view.Layer is not { } host) return;

            host.BackgroundColor = null;
            _linearGradient = GradientLayers.Apply(EnsureGradientLayer(host), gradient, view.Bounds);
            return;
        }

        if (brush is RadialGradientBrush radial)
        {
            // 与线性那条路完全对称，只换图层模式。
            view.WantsLayer = true;
            if (view.Layer is not { } host) return;

            host.BackgroundColor = null;
            _linearGradient = null;
            ApplyGradient(EnsureGradientLayer(host), radial);
            return;
        }

        if (brush is ImageBrush image)
        {
            // 底色同样清成 nil，理由与渐变一致：贴图可能带 alpha（要跟下层混色），
            // 也可能因为 Uniform 而留白（留白处该露出下层，而不是跟视图自己的底色叠）。
            view.WantsLayer = true;
            if (view.Layer is not { } host) return;

            host.BackgroundColor = null;

            // 解码失败时 ImageLayers.Apply 不抛异常，只让子层保持空白 ——
            // 与"认不出的形态降级为不干预"是同一种失败观：画不出来，但不打断。
            _linearGradient = null;
            ImageLayers.Apply(EnsureImageLayer(host), image);
            return;
        }

        // 纯色 / 不干预 / 认不出的形态：撤下背景子层，回到"layer 底色"这一条路。
        RemoveFillLayer();

        // null（不干预）与"本平台画不了的形态"收敛到同一个动作：撤下底色。
        // 两者在行为上没有任何区别，所以这里不必区分 —— 见 BrushExtensions.TryGetSolid。
        if (!brush.TryGetSolid(out var c))
        {
            // 撤下 layer 底色。注意<b>不再收回 WantsLayer</b>（2026-09 加边框时改）：
            // 边框与圆角也寄居在 layer 上，收回 WantsLayer 会把它们一起抹掉 ——
            // 于是"设了边框的容器恰好没设背景"就会丢掉整个边框。
            // 留着 WantsLayer=true 的代价只是一个空合成层，比静默丢边框小得多。
            if (view.Layer is { } existing)
            {
                // 圆角仍要靠 MasksToBounds 裁剪，所以只在没有圆角时才把它关掉。
                bool hasRadius = _cornerRadius.TopLeft > 0d || _cornerRadius.TopRight > 0d
                              || _cornerRadius.BottomRight > 0d || _cornerRadius.BottomLeft > 0d;
                existing.BackgroundColor = null;
                if (!hasRadius) existing.MasksToBounds = false;
            }

            return;
        }

        view.WantsLayer = true;
        if (view.Layer is not { } layer) return;

        // 用 NSColor 过渡再取 CGColor —— 而不是直接构造 CGColor：
        // CGColor 的构造 API 在不同 SDK 版本间有差异，绕开可以少一处版本敏感点。
        // 颜色空间统一为 sRGB（见 MacColors），与窗口背景及软件绘制保持一致，避免同一颜色出现色差。
        var nsColor = c.ToNSColor();

        layer.BackgroundColor = nsColor.CGColor;
    }

    /// <summary>
    /// 保证当前背景子层是一个 <c>CAGradientLayer</c>（渐变形态）。
    /// 已经是就复用（连续两次设渐变不该重建图层 —— 白白的分配，也会丢掉图层的隐式动画状态）。
    /// </summary>
    CAGradientLayer EnsureGradientLayer(CALayer host)
        => _fillLayer as CAGradientLayer ?? (CAGradientLayer)AttachFillLayer(host, new CAGradientLayer());

    /// <summary>
    /// 保证当前背景子层是一个普通 <c>CALayer</c>（贴图形态）。
    ///
    /// <para>
    /// <b>为什么两种形态要换层而不是共用一个</b>：<c>CAGradientLayer</c> 虽然也是
    /// <c>CALayer</c> 的子类，但它的绘制由 <c>Colors</c>/<c>Locations</c>/<c>StartPoint</c>/<c>EndPoint</c>
    /// 驱动，与继承来的 <c>Contents</c> 是两套互斥的内容来源，同时设上行为无定义。
    /// </para>
    /// </summary>
    CALayer EnsureImageLayer(CALayer host)
        => _fillLayer is { } existing && existing is not CAGradientLayer
            ? existing
            : AttachFillLayer(host, new CALayer());

    /// <summary>
    /// 把子层换成 <paramref name="layer"/> 并插到最底层。
    ///
    /// <para>
    /// <b>坐标系为什么可以直接搬</b>：AppKit 在 10.8 之后会把
    /// <c>view.Layer.GeometryFlipped</c> <b>自动设成与 <c>view.IsFlipped</c> 一致</b>，
    /// 而 <see cref="MxuiContainerView"/> 的 <c>IsFlipped</c> 是 <c>true</c> ——
    /// 于是宿主图层（连同位于其中的子层）的坐标就是"左上原点、Y 向下"，
    /// 与 iOS 上 CAGradientLayer 的文档语义一致，也与 Mxui 的相对坐标一致。
    /// 所以这里<b>不要</b>再去改 <c>GeometryFlipped</c>：父层已经翻过了，
    /// 子层再翻一次会把渐变上下颠倒。
    /// </para>
    ///
    /// <para>
    /// 索引 0 = 最底层：在视图自身底色之上、在所有子视图的图层之下，正是"背景"的位置。
    /// 圆角裁剪由宿主图层的 <c>MasksToBounds</c> 负责，它会一并作用于本子层 ——
    /// 所以"贴图 + 圆角"不需要额外处理（贴图<b>自身</b>的溢出裁剪是子层自己的事，
    /// 见 <see cref="ImageLayers"/>）。
    /// </para>
    /// </summary>
    CALayer AttachFillLayer(CALayer host, CALayer layer)
    {
        RemoveFillLayer();

        layer.Frame = host.Bounds;

        // macOS 的绑定里有 autoresizingMask（iOS 那边没有），让子层跟着宿主层尺寸伸缩。
        // SetFrame 里还有一次显式同步 —— 两道保险，因为本机跑不了 macOS，
        // "自动伸缩有没有生效"只有实机能证，代价只是一次赋值。
        layer.AutoresizingMask = CAAutoresizingMask.WidthSizable | CAAutoresizingMask.HeightSizable;

        host.InsertSublayer(layer, 0);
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
    /// <see cref="IBorder.BorderBrush"/> 的 AppKit 落地：写宿主 <c>CALayer</c> 的
    /// <c>BorderWidth</c> / <c>BorderColor</c> / <c>CornerRadius</c>。
    ///
    /// <para>
    /// <b>与 iOS 的关键差别：<c>WantsLayer</c> 必须先开</b>。
    /// UIKit 的 <c>UIView</c> <b>始终</b>有 layer（那是它的绘制基座），
    /// 而 AppKit 的 <c>NSView</c> 默认<b>没有</b> layer —— <c>View.Layer</c> 在
    /// <c>WantsLayer = true</c> 之前是 <c>null</c>，写任何 layer 属性都会静默丢失。
    /// 所以这里必须先开 WantsLayer，且<b>不能再像"撤下底色"那条路那样把它收回去</b>
    /// （见本方法里对 <c>_hasBorder</c> 的处置）。
    /// </para>
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>BorderColor</c>。</item>
    /// <item><see cref="LinearGradientBrush"/> —— <b>降级为不画边框</b>。
    /// 理由与 iOS 完全一致：CALayer 只收单色，渐变边框要另加 mask 机制，
    /// 在本框架其它平台尚无对照实现之前不单方面扩展语义。</item>
    /// <item><c>null</c>（不画）—— <c>BorderWidth = 0</c>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>四边不等宽取最大值、四角半径取最大值</b>：与 iOS 是同一条降级策略 ——
    /// CALayer 只有一根统一边框、一个统一半径，这让它成为真实的平台能力边界，
    /// 写在注释里而不是假装支持。理由详见 iOS 那份实现。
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

        _hasBorder = brush.TryGetSolid(out var c) && width > 0d;

        // 只有真的需要 layer 才开 WantsLayer：见上面的说明（AppKit 默认没有 layer）。
        // 注意条件是"有边框或有圆角"，不是只有边框 —— 圆角同样要靠 layer 才能生效。
        if (!_hasBorder && radius <= 0d)
        {
            // 两者都没有：如果 layer 已经存在就顺手清干净，但<b>不收回 WantsLayer</b> ——
            // 底色（SetBackground）可能正靠着它，收回去会把底色一起抹掉。
            if (view.Layer is { } idle)
            {
                idle.BorderWidth = 0f;
                idle.BorderColor = null;
                idle.CornerRadius = 0f;
            }

            // 边框/圆角都撤下了，裁剪条件因此变了（只剩 ClipToBounds 这一路）—— 重算一次。
            // 这里原来直接 return，于是"先设了 false 再撤边框"会停在错误的裁剪状态上。
            ApplyClipsToBounds();
            return;
        }

        view.WantsLayer = true;
        if (view.Layer is not { } layer) return;

        layer.BorderWidth = _hasBorder ? (nfloat)width : 0f;
        layer.CornerRadius = (nfloat)radius;
        layer.BorderColor = _hasBorder
            // 与底色走同一条路：NSColor 过渡再取 CGColor，颜色空间统一为 sRGB，
            // 避免同一颜色在边框与底色上出现色差（见 SetBackground）。
            ? c.ToNSColor().CGColor
            : null;

        // 圆角要真的把子视图裁掉才算"圆角容器"。AppKit 这边叫 MasksToBounds，
        // 与 UIKit 同名同义（见 iOS 那份实现）。
        //
        // ⚠️ 不要在这里直接写 layer.MasksToBounds —— 那会与 IClipBoundsSetter 那一路
        // 争抢同一个原生属性（谁后写谁生效）。统一由 ApplyClipsToBounds 合成一次写入。
        // 此时 WantsLayer 已置 true，view.Layer 一定存在（上面那行 return 已挡住没有 layer 的情形）。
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

    protected override PlatformView<NSView> CreatePlatformElement()
    {
        var view = new MxuiContainerView();
        return new PlatformView<NSView>(view, view.Handle, view.Dispose);
    }

    protected override void ConnectHandler(IPanel virtualView, PlatformView<NSView> platformView)
    {
        // 把虚拟视图传给平台视图子类，供 mouse 事件上报用。
        if (platformView.View is MxuiContainerView container)
        {
            container.Handler = new(this);
        }
    }

    protected override void DisconnectHandler(IPanel virtualView, PlatformView<NSView> platformView)
    {
        // 先摘背景子层：它由 Handler 创建、挂在宿主 layer 上，视图被回收前不摘掉会留下悬挂引用。
        RemoveFillLayer();

        // 撤下边框状态：视图可能被复用，留着 MasksToBounds / BorderWidth
        // 会让下一轮使用者继承上一轮的圆角裁剪。
        _hasBorder = false;
        _borderThickness = Thickness.Zero;
        _cornerRadius = CornerRadius.Zero;

        // 裁剪开关一并归零：可空字段回到"还没应用过"，下次连接时那个默认的 true
        // 才会被真的写下去（视图会被复用，原生值仍是上一轮的）。
        _clipToBounds = null;
        _cursor = null;

        if (platformView.View is MxuiContainerView host)
        {
            // 摘掉手势与指针回调入口：视图可能被复用，留着会让下一轮使用者
            // 继承上一轮的虚拟视图引用（与上面撤下边框/底色同立场）。
            host.Handler = null;

            if (host.Layer is { } layer)
            {
                layer.BorderWidth = 0f;
                layer.BorderColor = null;
                layer.CornerRadius = 0f;
            }

            // 裁剪走视图属性复位，与 SetClipToBounds 那一路同源
            //（有 layer 时 ApplyClipsToBounds 也会写 layer.MasksToBounds，
            //  这里只复位视图属性，免得同一个原生属性又长出第二个写入方）。
            host.ClipsToBounds = false;

            host.Subviews.ToArray().ToList().ForEach(s => s.RemoveFromSuperview());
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
    /// <b>AppKit 没有"按索引插入"的 API</b>，它的模型是
    /// <c>AddSubview(view, NSWindowOrderingMode.Above/Below, relativeTo)</c> ——
    /// 用"相对某个兄弟视图的上/下"来表达位置。所以这里分两步：
    /// 先 <c>AddSubview</c>（默认加到最上层），再按需要挪到正确的相对位置。
    /// </para>
    ///
    /// <para>
    /// <b>为什么用 Below + 参照物而不是 Above</b>：<c>Subviews</c> 数组里后面的在上面。
    /// 要插到 <c>index</c> 位，等价于"排在当前第 <c>index</c> 个兄弟的下面"。
    /// 当 <c>index == Count-1</c>（追加到末尾）时没有"下一个兄弟"，就直接留在最上层。
    /// </para>
    ///
    /// <para>
    /// 参照物取自 Core 的 <c>virtualView.Children[index]</c> 对应的原生视图 ——
    /// 这保证了"平台顺序"始终由"Core 顺序"推导出来，而不是各记一套。
    /// 详见 <see cref="LayoutCommands.Insert"/>。
    /// </para>
    /// </summary>
    static void MapAdd(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var container = viewHandler.PlatformView?.View;
        if (container is null) return;
        if (change.Child.Handler?.PlatformView?.View is not NSView childView) return;

        // 位置由随后的 SetFrame 决定，这里只管顺序。
        container.AddSubview(childView);

        // index < 0 表示"追加到末尾" —— AddSubview 已经放对了，直接返回。
        if (change.Index < 0) return;

        // 找"原本应该排在自己后面"的那个兄弟：它若存在，就插到它下面。
        // 注意参照物必须已挂在本容器上，否则 AppKit 行为未定义。
        var siblings = virtualView.Children;
        if (change.Index < siblings.Count - 1
            && siblings[change.Index + 1].Handler?.PlatformView?.View is NSView next
            && next.Superview == container)
        {
            container.AddSubview(childView, NSWindowOrderingMode.Below, next);
        }
    }

    static void MapRemove(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (change.Child.Handler?.PlatformView?.View is not NSView childView) return;
        if (childView.Superview != viewHandler.PlatformView?.View) return;

        childView.RemoveFromSuperview();
    }

    static void MapClear(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        var container = viewHandler.PlatformView?.View;
        if (container is null) return;

        // 遍历时移除会改动 Subviews 本身，先抓快照。
        foreach (var sub in container.Subviews.ToArray()) sub.RemoveFromSuperview();
    }

    internal void SyncFillLayerFrame(NSView view)
    {
        if (_linearGradient is { } brush && _fillLayer is { } layer)
            AppleLinearGradientLayer.SetFrame(layer, view.Bounds, brush);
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
}

/// <summary>
/// 翻转了坐标系的容器视图。
///
/// AppKit 默认原点在左下、Y 轴向上；Core 的布局统一用左上原点、Y 轴向下
/// （与 iOS / Android / WinForms / GTK / CSS 一致）。不翻转的话，StackPanel 里
/// 第二个控件会出现在窗口顶部而不是第一个下面。
/// </summary>
internal sealed class MxuiContainerView : NSView
{
    /// <summary>
    /// 对应的虚拟视图（仅当它实现 <see cref="IPointerTarget"/> 时非空）。
    /// 鼠标事件到达时向它上报。
    /// </summary>
    internal WeakReference<PanelHandler>? Handler { get; set; }
    private PanelHandler? Target => Handler?.TryGetTarget(out var handler) == true ? handler : null;
    private IPointerTarget? Owner => Target?.VirtualView as IPointerTarget;

    /// <summary>
    /// 对应的虚拟视图（仅当它实现 <see cref="IGestureTarget"/> 时非空）。
    /// 触控板手势事件到达时向它上报。macOS 只上报 pinch（MagnifyWithEvent）
    /// 与 rotate（RotateWithEvent）；pan / long press 平台无对应原生手势，永不上报。
    /// </summary>
    private IGestureTarget? GestureOwner => Target?.VirtualView as IGestureTarget;

    NSTrackingArea? _trackingArea;

    public MxuiContainerView() : base(new CGRect(0, 0, 0, 0))
    {
    }


    public override void SetFrameSize(CGSize newSize)
    {
        base.SetFrameSize(newSize);
        Target?.SyncFillLayerFrame(this);
    }

    public override bool IsFlipped => true;

    // ————————————— OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件） —————————————
    // AppKit 的拖放目的地必须是 NSView 子类覆写 NSDraggingDestination 协议方法 ——
    // 不能像 OLE / X11 那样"在窗口上注册一个回调"。所以能力落在本容器类上，
    // 由 WindowHandler 在【内容根】的容器上启用（EnableDropDestination）：
    //
    // 只给内容根注册意味着子视图都不是目的地 —— AppKit 的目的地解析（hit test 起）
    // 找不到更深的注册视图时会落到本视图，与 OLE"最近注册的祖先"、GTK DestSet 在
    // 窗口的语义一致：拖放到内容区任何位置，事件都从这里进 Core。
    //
    // 坐标：DraggingLocation 是窗口基坐标，ConvertPointFromView(…, null) 换到本视图
    // 本地 —— IsFlipped = true，Y 已向下，正好是 RouteSurface* 要的根视图本地坐标。

    /// <summary>拖放事件的路由出口（WindowHandler 提供）。返回目标接受的操作。
    /// <c>null</c> = 未启用（协议方法全部直通基类默认）。</summary>
    internal delegate DragEffect DropRouter(DragPhase phase, double x, double y, string? text,
        IReadOnlyList<DragFile>? files, DataTransferPackage? data, ModifierKeys modifiers, DragEffect allowed);

    bool _dropEnabled;
    DropRouter? _dropRouter;
    long _fileDropVersion;

    /// <summary>把本视图注册为拖放目的地（text / file-url 两类型）并接上路由出口。幂等。</summary>
    public void EnableDropDestination(DropRouter dropRouter)
    {
        ++_fileDropVersion; _dropRouter = dropRouter;
        if (_dropEnabled) return;
        // NSPasteboard.NSPasteboardTypeString 已标过时（建议枚举），但
        // RegisterForDraggedTypes 只收 string[] —— 直接用该常量背后的 UTI 字面量。
        // public.file-url = 从 Finder 拖来的文件（OLE 的 CF_HDROP 在本平台的对应物，v1.1）。
        RegisterForDraggedTypes(new string[] { "public.utf8-plain-text", "public.file-url" }.Concat(NSFilePromiseReceiver.ReadableDraggedTypes).Concat(MxuiApplication.SharedApplication.DragDrop.GetDataFormats().Select(MacOSClipboardPlatform.NativeFormat)).Distinct().ToArray());
        _dropEnabled = true;
    }

    /// <summary>停用：摘掉路由出口。注册的类型留着无害（不路由就不产生效果），
    /// 且 UnregisterForDraggedTypes 会连带影响其它注册者，不做。</summary>
    public void DisableDropDestination() { ++_fileDropVersion; _dropRouter = null; }

    static DragEffect Allowed(NSDragOperation mask)
    {
        var effects = DragEffect.None;
        if ((mask & NSDragOperation.Copy) != 0) effects |= DragEffect.Copy;
        if ((mask & NSDragOperation.Move) != 0) effects |= DragEffect.Move;
        if ((mask & NSDragOperation.Link) != 0) effects |= DragEffect.Link;
        return effects;
    }

    NSDragOperation RouteDrop(DragPhase phase, INSDraggingInfo sender)
    {
        var p = ConvertPointFromView(sender.DraggingLocation, null);
        // 文本与文件都是同步可读的（AppKit 与 GTK3 / iOS 不同，Enter / Over 阶段就有数据）。
        var pasteboard = sender.DraggingPasteboard;
        var text = pasteboard.GetStringForType("public.utf8-plain-text");
        IReadOnlyList<DragFile>? files = null;
        try
        {
            if (_dropRouter is null) return NSDragOperation.None;
            files = ReadFileUrls(pasteboard);
            var data = MacOSClipboardPlatform.ReadPackage(pasteboard, MxuiApplication.SharedApplication.DragDrop.GetDataFormats());
            var allowed = Allowed(sender.DraggingSourceOperationMask);
            var effect = _dropRouter(phase, p.X, p.Y, text, files, data, MacKeyMap.ToModifiers(NSEvent.CurrentModifierFlags), allowed);
            // File promises cannot materialize until PerformDragOperation.
            if (phase != DragPhase.Drop && effect == DragEffect.None && MacFilePromises.Contains(pasteboard))
                effect = DragEffect.Copy & allowed;
            var operation = NSDragOperation.None;
            if ((effect & DragEffect.Copy) != 0) operation |= NSDragOperation.Copy;
            if ((effect & DragEffect.Move) != 0) operation |= NSDragOperation.Move;
            if ((effect & DragEffect.Link) != 0) operation |= NSDragOperation.Link;
            return operation;
        }
        catch { return NSDragOperation.None; }
        finally { if (files is not null) foreach (var file in files) file.ImportFile?.Dispose(); }
    }

    /// <summary>读拖入的文件列表（v1.1）。Finder 给的是 <c>public.file-url</c>
    /// （<c>file://</c> URL 列表），按类取出 <see cref="NSUrl"/> 再还原成本地路径。
    /// 没带文件、或只带了非 file URL（http 链接等）时回 <c>null</c> —— 如实"本次没带文件"，
    /// 不伪造一个空文件。</summary>
    static IReadOnlyList<DragFile>? ReadFileUrls(NSPasteboard pasteboard)
    {
        var types = pasteboard.Types;
        if (types is null || Array.IndexOf(types, "public.file-url") < 0) return null;

        var objects = pasteboard.ReadObjectsForClasses(new[] { new ObjCRuntime.Class(typeof(NSUrl)) }, null);
        if (objects is null || objects.Length == 0) return null;

        var files = new List<DragFile>(Math.Min(objects.Length, TransferUriList.MaximumItems));
        try
        {
            foreach (var o in objects)
            {
                if (o is not NSUrl url || !url.IsFileUrl) continue;
                var path = url.Path;
                if (string.IsNullOrEmpty(path)) continue;
                // 拖目录也是合法的 file-url：如实收下（路径就是那个目录，不递归展开）。
                // 名字优先用 LastPathComponent —— 根目录之类没有末段时退回整条路径。
                if (files.Count == TransferUriList.MaximumItems) throw new FormatException("Too many native files.");
                files.Add(new DragFile(AppleFileImports.FromUrl(url)));
            }
            return files.Count > 0 ? files : null;
        }
        catch { foreach (var file in files) file.ImportFile?.Dispose(); throw; }
    }

    public override NSDragOperation DraggingEntered(INSDraggingInfo sender) => RouteDrop(DragPhase.Enter, sender);

    public override NSDragOperation DraggingUpdated(INSDraggingInfo sender) => RouteDrop(DragPhase.Over, sender);

    public override void DraggingExited(INSDraggingInfo? sender)
    {
        // Drop 成功后 AppKit 不回 Exited；走 Drop 时引擎侧目标已清空，Leave 是天然无操作。
        var p = sender is { } info ? ConvertPointFromView(info.DraggingLocation, null) : default;
        _dropRouter?.Invoke(DragPhase.Leave, p.X, p.Y, null, null, null,
            MacKeyMap.ToModifiers(NSEvent.CurrentModifierFlags), sender is null ? DragEffect.Copy : Allowed(sender.DraggingSourceOperationMask));
    }

    public override bool PrepareForDragOperation(INSDraggingInfo sender) => true;

    public override bool PerformDragOperation(INSDraggingInfo sender)
    {
        if (MacFilePromises.Contains(sender.DraggingPasteboard))
        {
            var version = ++_fileDropVersion; var router = _dropRouter;
            var point = ConvertPointFromView(sender.DraggingLocation, null);
            var modifiers = MacKeyMap.ToModifiers(NSEvent.CurrentModifierFlags);
            var allowed = Allowed(sender.DraggingSourceOperationMask);
            if (router is null || allowed == DragEffect.None) return false;
            ReceivePromises(); return true;
            async void ReceivePromises()
            {
                try
                {
                    using var batch = await MacFilePromises.ReadAsync(sender.DraggingPasteboard);
                    if (batch is null) return;
                    var files = batch.Files.Select(file => new DragFile(file)).ToArray();
                    await MxuiApplication.SharedApplication.Dispatcher.InvokeAsync(() =>
                    { if (Handle != IntPtr.Zero && version == _fileDropVersion && ReferenceEquals(router, _dropRouter)) router(DragPhase.Drop, point.X, point.Y, null, files, DataTransferPackage.Empty, modifiers, allowed); });
                }
                catch { /* Native callback lifetime/cancellation must not escape. */ }
            }
        }
        ++_fileDropVersion;
        return RouteDrop(DragPhase.Drop, sender) != NSDragOperation.None;
    }

    // —— hover 支持：NSTrackingArea 让 mouseEntered/mouseExited 能触发 ——
    public override void UpdateTrackingAreas()
    {
        base.UpdateTrackingAreas();
        if (_trackingArea is not null) RemoveTrackingArea(_trackingArea);
        _trackingArea = new NSTrackingArea(
            Bounds,
            NSTrackingAreaOptions.MouseEnteredAndExited | NSTrackingAreaOptions.ActiveAlways | NSTrackingAreaOptions.InVisibleRect,
            this,
            null);
        AddTrackingArea(_trackingArea);
    }

    public override void MouseDown(NSEvent theEvent)
    {
        base.MouseDown(theEvent);
        var args = MakeArgs(theEvent, PointerPhase.Pressed);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        Owner?.OnPointerPressed(args);
    }

    public override void MouseUp(NSEvent theEvent)
    {
        base.MouseUp(theEvent);
        var args = MakeArgs(theEvent, PointerPhase.Released);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        Owner?.OnPointerReleased(args);
    }

    public override void MouseMoved(NSEvent theEvent)
    {
        base.MouseMoved(theEvent);
        var args = MakeArgs(theEvent, PointerPhase.Moved);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        Owner?.OnPointerMoved(args);
    }

    public override void MouseDragged(NSEvent theEvent)
    {
        base.MouseDragged(theEvent);
        var args = MakeArgs(theEvent, PointerPhase.Moved);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        Owner?.OnPointerMoved(args);
    }

    public override void MouseEntered(NSEvent theEvent)
    {
        base.MouseEntered(theEvent);
        var args = MakeArgs(theEvent, PointerPhase.Entered);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        Owner?.OnPointerEntered(args);
    }

    public override void MouseExited(NSEvent theEvent)
    {
        base.MouseExited(theEvent);
        var args = MakeArgs(theEvent, PointerPhase.Exited);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        Owner?.OnPointerExited(args);
    }

    public override void ScrollWheel(NSEvent theEvent)
    {
        base.ScrollWheel(theEvent);
        var args = MakeArgs(theEvent, PointerPhase.WheelChanged);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        Owner?.OnPointerWheelChanged(args);
    }

    // —— 触控板手势：macOS 的 magnification / rotation 由 NSEvent 直接带来 ——
    // Magnification 是增量（如 0.1 = 本帧放大 10%），加 1.0 还原成缩放因子。
    // Rotation 是弧度，转成度。
    // 平移与长按在 macOS 上没有等价的原生手势事件，按"平台不支持的手势永不上报"原则不实现。
    public override void MagnifyWithEvent(NSEvent theEvent)
    {
        base.MagnifyWithEvent(theEvent);
        // 透传给全局指针状态服务：手势事件更新 Gesture 字段。
        // Magnification 是增量（0.1 = 本帧放大 10%），+1.0 还原成缩放因子，
        // 与下面交给 OnPinch 的 Scale 字段同源 —— 两者不应漂移。
        MxuiApplication.SharedApplication.PointerState.UpdateFromGestureEvent(
            GestureType.Pinch, GesturePhase.Changed, scale: (double)theEvent.Magnification + 1.0);
        if (GestureOwner is not { } owner) return;
        var localPoint = ConvertPointFromView(theEvent.LocationInWindow, null);
        owner.OnPinch(new GestureEventArgs
        {
            Scale = (double)theEvent.Magnification + 1.0,
            X = (double)localPoint.X,
            Y = (double)localPoint.Y,
            Timestamp = theEvent.Timestamp * 1000.0,
            NativeEvent = theEvent,
        });
    }

    public override void RotateWithEvent(NSEvent theEvent)
    {
        base.RotateWithEvent(theEvent);
        // 透传给全局指针状态服务：手势事件更新 Gesture 字段。
        // Rotation 是弧度，与下面 OnRotate 的字段保持同源（OnRotate 内部转度）。
        MxuiApplication.SharedApplication.PointerState.UpdateFromGestureEvent(
            GestureType.Rotate, GesturePhase.Changed, rotation: (double)theEvent.Rotation * (180.0 / Math.PI));
        if (GestureOwner is not { } owner) return;
        var localPoint = ConvertPointFromView(theEvent.LocationInWindow, null);
        owner.OnRotate(new GestureEventArgs
        {
            Rotation = (double)theEvent.Rotation * (180.0 / Math.PI),
            X = (double)localPoint.X,
            Y = (double)localPoint.Y,
            Timestamp = theEvent.Timestamp * 1000.0,
            NativeEvent = theEvent,
        });
    }

    /// <summary>
    /// 把 <see cref="NSEvent"/> 转成 <see cref="PointerEventArgs"/>。
    /// 坐标用 <c>ConvertPointFromView</c> 转成视图本地坐标（IsFlipped=true 保证左上原点）。
    /// </summary>
    PointerEventArgs MakeArgs(NSEvent e, PointerPhase phase)
    {
        var windowPoint = e.LocationInWindow;
        var localPoint = ConvertPointFromView(windowPoint, null);

        var button = phase switch
        {
            PointerPhase.Pressed or PointerPhase.Released => MapButton(e.ButtonNumber),
            _ => MouseButton.None,
        };

        return new PointerEventArgs(phase, PointerDeviceType.Mouse)
        {
            Button = button,
            Modifiers = NseventPointerMapping.MapModifiers(e.ModifierFlags),
            X = localPoint.X,
            Y = localPoint.Y,
            IsPreciseWheel = phase == PointerPhase.WheelChanged && e.HasPreciseScrollingDeltas,
            DeltaX = phase == PointerPhase.WheelChanged ? AppleWheel.MacDelta(e.ScrollingDeltaX, e.HasPreciseScrollingDeltas) : null,
            DeltaY = phase == PointerPhase.WheelChanged ? AppleWheel.MacDelta(e.ScrollingDeltaY, e.HasPreciseScrollingDeltas) : null,
            Pressure = phase is PointerPhase.Pressed or PointerPhase.Moved or PointerPhase.Released ? (double?)e.Pressure : null,
            Timestamp = e.Timestamp * 1000.0,
            NativeEvent = e,
        };
    }

    static MouseButton MapButton(nint buttonNumber) => buttonNumber switch
    {
        0 => MouseButton.Left,
        1 => MouseButton.Right,
        2 => MouseButton.Middle,
        3 => MouseButton.X1,
        4 => MouseButton.X2,
        _ => MouseButton.None,
    };
}
