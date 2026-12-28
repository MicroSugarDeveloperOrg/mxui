using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Shared;
using IPanelHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPanel, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Controls.Canvas>>;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// 容器的 WinUI 实现。
///
/// WinUI 3 原生已有 Canvas，它支持绝对坐标（Canvas.SetLeft / SetTop）
/// 正好匹配 Core 布局算出来的 Rect。平台侧不做任何额外布局，只负责
/// 把子视图挂到 Canvas 上并按 SetFrame 设置坐标。
///
/// <para>
/// SetFrame 处理的是<b>本容器自身</b>在父容器里的位置与尺寸 —— 因为容器在 Core 里
/// 同样也是"别人的子视图"。注意 WinUI 的 Canvas.SetLeft/SetTop 是设在<b>子元素</b>上的
/// 附加属性，只有当该元素的直接父级是 Canvas 时才生效；本 Handler 的平台视图恰好是
/// Canvas，而其父级也是别的 PanelHandler 的 Canvas，所以对得上。
/// </para>
/// </summary>
public class PanelHandler : ViewHandler<IPanel, PlatformView<Canvas>>, IPanelHandler, IBackgroundSetter, IBorderSetter, IClipBoundsSetter, ICursorSetter, IPointerLocker
{
    public PanelHandler() : base(PanelMapper, PanelCommandMapper) { }

    /// <summary>
    /// 最近一次下发的 <see cref="IView.ClipToBounds"/>。初值 <c>null</c> = "还没应用过"。
    ///
    /// <para>
    /// <b>这里可空是必需的</b>：WinUI 的 <c>UIElement.Clip</c> 默认是 <c>null</c>（<b>不裁</b>），
    /// 与框架默认值（<c>true</c>，要裁）相反 ⇒ 装配时那次 <c>SetClipToBounds(true)</c>
    /// <b>必须真的写下去</b>。字段初值若写成 <c>true</c>，那次写入会被"值没变"的优化吃掉。
    /// </para>
    /// </summary>
    bool? _clipToBounds;

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 WinUI 落地：<c>UIElement.Clip</c>。
    ///
    /// <para>
    /// <b>本平台双向都支持</b>：<c>true</c> → 一个覆盖整块画布的
    /// <c>RectangleGeometry</c>；<c>false</c> → <c>null</c>。
    /// 官方文档原文：<i>"The clipped area isn't hit-testable."</i>
    /// —— 与 GTK4 的 <c>Overflow.Hidden</c> 同侧（连交互一起裁），
    /// 与 iOS 的"看得见但点不到"相反。
    /// </para>
    ///
    /// <para>
    /// <b>裁的是整棵子树</b>：<c>Clip</c> 作用在元素及其所有后代上，不需要逐个同步 ——
    /// 这正是"容器裁子视图"想要的效果。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>与另外七桥最大的不同：这里的裁剪矩形是显式几何，不会跟着
    /// <c>Width</c>/<c>Height</c> 走</b>。所以尺寸一变就必须重设，
    /// 挂点有两处（都在下面）：<see cref="OnCanvasSizeChanged"/>（布局落定后的权威时机）
    /// 与 <c>MapSetFrame</c>（同一次布局里顺手确认一次）。
    /// 漏掉任何一处，表现都是"窗口变大后内容被裁在旧尺寸上"。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>未跑窗口验证</b>：依据是 MS Learn 的原文 + 绑定 API 存在，本机没有跑 XAML 窗口。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        if (_clipToBounds == clipToBounds) return;
        _clipToBounds = clipToBounds;
        ApplyClipToBounds();
    }

    WinUICursor? _cursor;
    void ICursorSetter.SetCursor(CursorShape shape) => _cursor?.Set(shape);

    // 指针锁定状态。
    bool _isPointerLocked;

    // WinUI 没有托管的 ClipCursor / ShowCursor —— 指针锁定走 Win32 互操作。
    // WinUI 3 的 UIElement 不直接暴露所在窗口的 HWND，所以 ClipCursor 的限制矩形
    // 暂时取不到屏幕坐标；ShowCursor(false) 是可靠的隐藏手段，
    // UnlockPointer 里仍调 ClipCursor(IntPtr.Zero) 兜底释放。
    [DllImport("user32.dll")]
    static extern int ShowCursor(bool bShow);

    [DllImport("user32.dll")]
    static extern bool ClipCursor(ref RECT lpRect);

    [DllImport("user32.dll")]
    static extern bool ClipCursor(IntPtr lpRect);

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    // —— 全局指针监控 ——
    // 本 Handler **不再**实现轮询（旧的 IPointerPoller 已退役）。
    // 读"指针此刻在屏幕哪儿、按着什么键"是操作系统级事实，与有没有视图无关，
    // 挂在视图 Handler 上等于"读全局事实要先找个视图借道"——
    // 现在它走应用级平台服务通道：Mxui.WinUI/PointerMonitorProvider.cs，
    // 由宿主用 .UsePointerMonitor<PointerMonitorProvider>() 注册。
    // 本 Handler 只负责"事件通道"：指针事件到达时喂 PointerStateService（视图本地坐标）。

    /// <summary>
    /// <see cref="IPointerLocker"/> 的 WinUI 落地：WinUI 没有托管的 ClipCursor/ShowCursor API，
    /// 通过 Win32 互操作 <c>ShowCursor(false)</c> 隐藏光标。
    /// </summary>
    public void LockPointer()
    {
        ShowCursor(false);
        _isPointerLocked = true;
        PointerLockChanged?.Invoke(this, EventArgs.Empty);
    }

    public void UnlockPointer()
    {
        ClipCursor(IntPtr.Zero);
        ShowCursor(true);
        _isPointerLocked = false;
        PointerLockChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool IsPointerLocked => _isPointerLocked;

    public event EventHandler? PointerLockChanged;

    /// <summary>把当前裁剪意图落到平台视图自己的画布上。</summary>
    void ApplyClipToBounds()
    {
        if (PlatformView?.View is { } canvas) ApplyClipToBounds(canvas);
    }

    /// <summary>
    /// 把裁剪矩形对齐到画布当前尺寸。
    ///
    /// <para>
    /// <b>为什么用 <c>ActualWidth/ActualHeight</c> 优先</b>：<c>Clip</c> 是与 XAML 布局无关的
    /// 显式几何，必须用"布局算完之后"的真实尺寸。而 <c>Width</c>/<c>Height</c> 在
    /// 只有 <c>MapSetFrame</c> 落过的瞬间就已经是对的值，所以拿它兜底
    /// （与 <c>SyncOverlaySize</c> 用 <c>Actual*</c> 的理由一致：设值处读到的 <c>Actual*</c> 是旧值）。
    /// </para>
    ///
    /// <para>
    /// <b>尺寸还没落定时宁可不动</b>：此时画布尺寸是 <c>NaN</c>（WinUI 的
    /// <c>FrameworkElement.Width/Height</c> 初值），写一个 NaN 或 0 尺寸的裁剪矩形
    /// 等于"把内容整个藏起来"，比不裁更坏。等 <c>SizeChanged</c> 那一趟再设。
    /// </para>
    /// </summary>
    void ApplyClipToBounds(Canvas canvas)
    {
        if (_clipToBounds != true)
        {
            // 不裁：清掉本地值（= 默认状态），而不是塞一个超大矩形。
            if (canvas.Clip is not null) canvas.Clip = null;
            return;
        }

        double w = canvas.ActualWidth > 0d ? canvas.ActualWidth : canvas.Width;
        double h = canvas.ActualHeight > 0d ? canvas.ActualHeight : canvas.Height;
        if (double.IsNaN(w) || double.IsNaN(h) || w <= 0d || h <= 0d) return;

        canvas.Clip = new Microsoft.UI.Xaml.Media.RectangleGeometry
        {
            Rect = new Windows.Foundation.Rect(0d, 0d, w, h),
        };
    }

    // 描边用的叠加层。WinUI 的 Canvas 自身没有边框属性，所以另挂一个 Border 元素
    // 铺满整个画布当"画框"。它是 Children 里的<b>最后一个</b>，永远画在最上 ——
    // 恰好就是边框该在的 z 序（填充在下、内容居中、描边在上）。
    //
    // 注意它必须"按需创建"：没有边框的容器（绝大多数）不该多出一个元素，
    // 那会白白多一层 XAML 节点并且参与命中测试。
    Microsoft.UI.Xaml.Controls.Border? _borderOverlay;

    // 最近一次下发的填充与圆角。填充走哪条通道（Canvas.Background 还是底层叠加层）
    // 取决于圆角是否为 0，而 Background 与 CornerRadius 是两个独立的映射键 ——
    // 任何一个到达时都要拿"这一刻"的另一个值重算，所以状态留在 handler 上
    //（与 WinForms / GTK 侧同一做法）。
    Brush? _background;
    CornerRadius _cornerRadius = CornerRadius.Zero;

    // 填充用的底层叠加层。Canvas.Background（即 Panel.Background）是矩形通道，
    // 不吃圆角 —— 圆角填充唯一的原生路是 XAML Border 的 Background + CornerRadius
    //（画笔会被裁进圆角几何，渐变同样适用）。它是 Children 里的<b>第一个</b>，
    // 永远画在最底，正是填充该在的 z 序；同样"按需创建"。
    Microsoft.UI.Xaml.Controls.Border? _backgroundOverlay;

    // 叠加层的尺寸跟随器。Canvas 不会拉伸子元素 —— NaN 尺寸的空 Border 只会
    // 量出自身边框厚度（约 0×0），叠加层因此必须显式同步画布实际尺寸。
    // 时机只能用 SizeChanged：MapSetFrame 写完 canvas.Width/Height 后，
    // ActualWidth/Height 要等布局结束才更新，设值处读到的还是旧值。
    Microsoft.UI.Xaml.SizeChangedEventHandler? _sizeHandler;

    /// <summary>
    /// <see cref="IView.Background"/> 的 WinUI 落地：圆角为 0 时写 <c>Canvas.Background</c>，
    /// 圆角非 0 时改画在底层叠加的 <c>Border</c> 元素上（见 <see cref="ApplyRoundedBackground"/>）。
    ///
    /// 这是 WinUI 比 WinForms 省事的地方 —— <c>Panel.Background</c> 是框架内建的
    /// 依赖属性，直接接收 <c>Brush</c>，不需要像窗口那边绕到内容根元素上
    /// （WinUI 的 <c>Window</c> 本身没有 Background）。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>SolidColorBrush</c>。</item>
    /// <item><see cref="LinearGradientBrush"/> —— 原生 <c>LinearGradientBrush</c>。
    /// 这是<b>零换算</b>的一条路：WinUI 的 <c>MappingMode</c> 默认就是
    /// <c>RelativeToBoundingBox</c>，起止点用的正是 0~1 相对坐标，
    /// 与 Mxui 的坐标模型完全同构，连 <see cref="LinearGradientProjection"/> 都不需要。</item>
    /// <item><see cref="RadialGradientBrush"/> —— 原生 <c>RadialGradientBrush</c>，
    /// 同样是<b>零换算</b>：<c>Center</c> / <c>RadiusX</c> / <c>RadiusY</c> / <c>GradientOrigin</c>
    /// 全部收 0~1 相对值，与 Mxui 的属性逐一对应
    /// （已用 Cecil 核对过 2.x 的真实签名，见 <see cref="CreateRadialGradientBrush"/>）。
    /// WinUI 与 CSS 是八个平台里<b>唯二</b>能表达偏移焦点（<c>GradientOrigin</c>）的两条路。</item>
    /// <item><see cref="ImageBrush"/> —— 原生 <c>ImageBrush</c> + <c>BitmapImage</c>
    /// （<see cref="ImageStretch"/> 与 WinUI 的 <c>Stretch</c> 四个成员一一对应）。
    /// <b>三种来源形态都支持</b>：<c>Path</c> 直接用；<c>Bytes</c> / <c>Stream</c> 先落临时文件
    /// 再用绝对 URI 同步加载 —— 本平台收流只能走 <c>SetSourceAsync</c>（异步），
    /// 而属性映射是同步路径，在那里阻塞等待会把 UI 线程置于死锁风险中（映射往往发生在布局过程中）。</item>
    /// <item>其余形态 —— <b>降级为不干预</b>，
    /// 清掉本地值让主题重新接管。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么不需要在 SetFrame 里重算</b>：相对坐标由 XAML 在布局时自己解析，
    /// 元素尺寸变了渐变会自动跟着变，不存在 CSS 那种"角度写死在样式里"的问题。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } canvas) return;
        _background = brush;

        // 圆角非 0：Canvas.Background 画不出圆角（矩形通道），填充改画在底层叠加的
        // XAML Border 上 —— CornerRadius 会把它的 Background 裁进圆角几何。
        if (!_cornerRadius.IsZero)
        {
            ApplyRoundedBackground(canvas);
            return;
        }

        // 矩形快路径：先撤下可能残留的底层叠加层（圆角刚收回 0 的场合）。
        if (_backgroundOverlay is not null)
        {
            canvas.Children.Remove(_backgroundOverlay);
            _backgroundOverlay = null;
        }

        var fill = ToWinUIFillBrush(brush);
        if (fill is null)
        {
            // 不干预（null）、认不出的形态，以及贴图里连 URI 都拼不出来的来源
            //（空来源 / 字节读不出来 / 临时目录不可写）：清除本地值，让主题（ThemeResource）重新接管。
            canvas.ClearValue(Microsoft.UI.Xaml.Controls.Panel.BackgroundProperty);
            return;
        }

        canvas.Background = fill;
    }

    /// <summary>
    /// 把圆角填充画到<b>底层</b>叠加的 XAML <c>Border</c> 上（Children[0]，压在所有内容之下）。
    ///
    /// <para>
    /// <b>与描边叠加层的分工</b>：填充叠加层在<b>最底</b>、描边叠加层在<b>最上</b>，
    /// 正好是 <see cref="IBorder"/> 定的 z 序（填充在最底、内容居中、描边在上）。
    /// 两层都按需存在，互不依赖 —— 只设圆角填充、不描边的容器只有底层那一个。
    /// </para>
    ///
    /// <para>
    /// <c>_background</c> 为 null（不干预）或认不出的形态时撤下叠加层并清掉
    /// <c>Canvas.Background</c> —— 与矩形通道的降级动作保持一致。
    /// </para>
    /// </summary>
    void ApplyRoundedBackground(Canvas canvas)
    {
        var brush = ToWinUIFillBrush(_background);

        if (brush is null)
        {
            canvas.ClearValue(Microsoft.UI.Xaml.Controls.Panel.BackgroundProperty);
            if (_backgroundOverlay is not null)
            {
                canvas.Children.Remove(_backgroundOverlay);
                _backgroundOverlay = null;
            }
            return;
        }

        var overlay = _backgroundOverlay;
        if (overlay is null)
        {
            // 与描边叠加层同一个理由：纯装饰，不该拦住下层内容的命中测试。
            overlay = new Microsoft.UI.Xaml.Controls.Border { IsHitTestVisible = false };
            _backgroundOverlay = overlay;
        }

        overlay.Background = brush;
        overlay.CornerRadius = new Microsoft.UI.Xaml.CornerRadius(
            Math.Max(0d, _cornerRadius.TopLeft), Math.Max(0d, _cornerRadius.TopRight),
            Math.Max(0d, _cornerRadius.BottomRight), Math.Max(0d, _cornerRadius.BottomLeft));

        // 填充不能再留在 Canvas.Background 上 —— 否则矩形底色会从圆角外面透出来。
        canvas.ClearValue(Microsoft.UI.Xaml.Controls.Panel.BackgroundProperty);

        EnsureOverlayAtBottom(canvas, overlay);
    }

    /// <summary>
    /// 把填充叠加层放进 Children 并保证它排在<b>第一个</b>（镜像描边侧的
    /// <see cref="EnsureOverlayOnTop"/>）。它占据 Children[0] 意味着 Core 的子视图
    /// 索引要整体 +1 才能对上 —— 见 <see cref="MapAdd"/> 里的偏移。
    /// </summary>
    void EnsureOverlayAtBottom(Canvas canvas, Microsoft.UI.Xaml.Controls.Border overlay)
    {
        if (canvas.Children.Contains(overlay)) canvas.Children.Remove(overlay);
        canvas.Children.Insert(0, overlay);

        // 定位归零；尺寸显式跟随画布（Canvas 不拉伸子元素，见 SyncOverlaySize 的说明）。
        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(overlay, 0d);
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(overlay, 0d);
        SyncOverlaySize(canvas);
    }

    /// <summary>
    /// 把 Mxui 的渐变搬到 WinUI 的渐变上。
    ///
    /// 起止点是<b>直接搬</b>的：WinUI 的 <c>LinearGradientBrush.MappingMode</c> 默认
    /// <c>RelativeToBoundingBox</c>，坐标含义与 <see cref="Media.LinearGradientBrush"/>
    /// 完全一致（<c>(0,0)</c> 左上、<c>(1,1)</c> 右下，且允许越界）。
    /// 色标也直接搬 —— Mxui 在构造时已经排好序并钳过位，与 XAML 的要求一致。
    ///
    /// <para>
    /// <b>为什么是 internal 而不是 private</b>：窗口的内容根元素也是同一个
    /// <c>Panel</c>，窗口级渐变要复用这同一个方法（见 WindowHandler）。
    /// 与"窗口的 <c>Window</c> 类没有 Background、只能画在内容根元素上"是同一件事。
    /// </para>
    /// </summary>
    internal static Microsoft.UI.Xaml.Media.LinearGradientBrush CreateGradientBrush(LinearGradientBrush gradient)
    {
        var brush = new Microsoft.UI.Xaml.Media.LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(gradient.StartPoint.X, gradient.StartPoint.Y),
            EndPoint = new Windows.Foundation.Point(gradient.EndPoint.X, gradient.EndPoint.Y),
            SpreadMethod = (Microsoft.UI.Xaml.Media.GradientSpreadMethod)gradient.SpreadMethod, // standard SpreadMethod, native
        };

        foreach (var stop in gradient.GradientStops)
        {
            brush.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop
            {
                Offset = stop.Offset,
                Color = Windows.UI.Color.FromArgb(stop.Color.A, stop.Color.R, stop.Color.G, stop.Color.B),
            });
        }

        return brush;
    }

    /// <summary>
    /// 把 Mxui 的径向渐变搬到 WinUI 的径向渐变上。
    ///
    /// <para>
    /// <b>又是一条零换算的路</b>：WinUI 的 <c>RadialGradientBrush</c> 与
    /// <see cref="Media.RadialGradientBrush"/> 的属性是一一对应的 ——
    /// <c>Center</c>（圆心）、<c>RadiusX</c> / <c>RadiusY</c>（椭圆半径）、
    /// <c>GradientOrigin</c>（焦点），全部收 <c>RelativeToBoundingBox</c> 语义的 0~1 相对值。
    /// 这一点在写代码前用 Cecil 核对过真实签名（NETStandard 下 WinUI 的
    /// <c>RadialGradientBrush</c> 曾有过 <c>RadiusX/RadiusY</c> 与单一 <c>Radius</c> 的取舍），
    /// 不靠 XAML 文档的印象。
    /// </para>
    ///
    /// <para>
    /// <b>唯一需要显式写的是 <c>MappingMode</c></b>：虽然它默认就是
    /// <c>RelativeToBoundingBox</c>，但这里仍然写死一次 ——
    /// 这个 Brush 实例是框架构造后交给 XAML 的，万一将来有人改了默认值或
    /// 从 <c>RelativeToBoundingBox</c> 的绝对模式 Round-trip 回来，
    /// 显式声明能让"Mxui 的相对坐标"这条契约不依赖框架默认值。
    /// 与 <see cref="CreateGradientBrush"/> 依赖默认值不同：那边是内部实现细节，
    /// 这边是跨版本的契约，值得多写一行。
    /// </para>
    /// </summary>
    internal static Microsoft.UI.Xaml.Media.RadialGradientBrush CreateRadialGradientBrush(RadialGradientBrush gradient)
    {
        var brush = new Microsoft.UI.Xaml.Media.RadialGradientBrush
        {
            MappingMode = Microsoft.UI.Xaml.Media.BrushMappingMode.RelativeToBoundingBox,
            SpreadMethod = (Microsoft.UI.Xaml.Media.GradientSpreadMethod)gradient.SpreadMethod,
            Center = new Windows.Foundation.Point(gradient.Center.X, gradient.Center.Y),
            RadiusX = gradient.RadiusX,
            RadiusY = gradient.RadiusY,
            GradientOrigin = new Windows.Foundation.Point(gradient.Origin.X, gradient.Origin.Y),
        };

        foreach (var stop in gradient.GradientStops)
        {
            brush.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop
            {
                Offset = stop.Offset,
                Color = Windows.UI.Color.FromArgb(stop.Color.A, stop.Color.R, stop.Color.G, stop.Color.B),
            });
        }

        return brush;
    }

    /// <summary>
    /// <see cref="IBorder"/> 的 WinUI 落地：在画布上叠一个铺满的 <c>Border</c> 元素。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>Border.BorderBrush</c>（原生可编程边框）。</item>
    /// <item><see cref="LinearGradientBrush"/> —— <b>同样支持</b>：
    /// WinUI 的 <c>BorderBrush</c> 接受任意 <c>Brush</c>，渐变描边是原生能力
    /// （与 WinForms 的 GDI+ <c>Pen</c> 只能吃纯色不同）。</item>
    /// <item><c>null</c>（不画）—— 把叠加层从 Children 里摘掉。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么用叠加层而不是包一层 <c>Border</c> 容器</b>：
    /// 若把 Canvas 换成"Border 里套 Canvas"，本 handler 的平台视图类型就得变
    /// （<c>PlatformView&lt;Canvas&gt;</c> → <c>PlatformView&lt;Border&gt;</c>），
    /// 而 <c>Canvas.SetLeft/SetTop</c> 这些附加属性only在其直接父级是 Canvas 时生效 ——
    /// 换掉之后<b>本容器自己作为子视图被定位</b>的那条路会一起断掉（见 MapSetFrame）。
    /// 叠加层方案不动既有结构，只是多一个永远铺满的兄弟元素。
    /// </para>
    ///
    /// <para>
    /// <b>叠加层永远保持在 Children 末尾</b>：边框必须画在内容之上。
    /// 而 MapAdd 会按 Core 的索引插入子视图，可能把新子视图插到叠加层后面 ——
    /// 所以每次加/移除子视图后都要把叠加层挪回末尾（见 <see cref="EnsureOverlayOnTop"/>）。
    /// </para>
    ///
    /// <para>
    /// <b>圆角同时作用于内容裁剪</b>：<c>Border</c> 的 <c>CornerRadius</c> 会连带裁剪其内容。
    /// 但本叠加层内部<b>没有内容</b>（它只是画框），子视图在它下面的 Canvas 上，
    /// 所以圆角只影响描边本身 —— 内容不会被裁成圆角。
    /// 这与 WPF 一致（WPF 的 CornerRadius 也不让内容避让），各平台行为因此统一。
    /// </para>
    /// </summary>
    void IBorderSetter.SetBorder(Thickness thickness, Brush? brush, CornerRadius cornerRadius)
    {
        if (PlatformView?.View is not { } canvas) return;

        _cornerRadius = cornerRadius;

        // 圆角变了，填充的通道要跟着搬（Canvas.Background ↔ 底层叠加层）——
        // Background 键的映射不会因圆角变化再触发，必须在这里补一次。
        // SetBackground 幂等：值没变时各分支自己短路，不会引起多余重绘。
        ((IBackgroundSetter)this).SetBackground(_background);

        // 贴图描边本框架不做（理由见 ToWinUIStrokeBrush）——
        // 连叠加层都不建，免得在 Children 里留一个永远透明的元素。
        bool draws = brush is not null && brush is not ImageBrush && HasAnyThickness(thickness);

        if (!draws)
        {
            // 不画边框 → 把叠加层摘掉，让容器回到"一个子元素都不多"的状态。
            if (_borderOverlay is not null)
            {
                canvas.Children.Remove(_borderOverlay);
                _borderOverlay = null;
            }
            return;
        }

        var overlay = _borderOverlay;
        if (overlay is null)
        {
            overlay = new Microsoft.UI.Xaml.Controls.Border();
            // 叠加层不参与命中测试：否则它会拦住所有落在边框区域内的点击，
            // 让用户点不到下层的子视图。边框是纯装饰，不该吃掉输入。
            overlay.IsHitTestVisible = false;
            _borderOverlay = overlay;
        }

        // 四边不同宽时 WinUI 的 BorderThickness 能如实表达，直接搬。
        overlay.BorderThickness = new Microsoft.UI.Xaml.Thickness(
            Math.Max(0d, thickness.Left), Math.Max(0d, thickness.Top),
            Math.Max(0d, thickness.Right), Math.Max(0d, thickness.Bottom));

        overlay.BorderBrush = ToWinUIStrokeBrush(brush);

        // 半径钳到半宽半高，与其余平台一致（避免四角圆弧交叠）。
        // 这里用 Max 当代表值：Border 要求四角各自设，但超限时 WinUI 会自己处理，
        // 我们只在"明显超限"时先收一下，避免不同平台的视觉差异。
        overlay.CornerRadius = new Microsoft.UI.Xaml.CornerRadius(
            Math.Max(0d, cornerRadius.TopLeft), Math.Max(0d, cornerRadius.TopRight),
            Math.Max(0d, cornerRadius.BottomRight), Math.Max(0d, cornerRadius.BottomLeft));

        EnsureOverlayOnTop(canvas, overlay);
    }

    /// <summary>四边是否至少有一边非零。全零时不画（零宽的线画不出来）。</summary>
    static bool HasAnyThickness(Thickness t) =>
        t.Left > 0d || t.Top > 0d || t.Right > 0d || t.Bottom > 0d;

    /// <summary>
    /// 把叠加层放进 Children 并保证它排在<b>最后一个</b>。
    ///
    /// <para>
    /// 不做"已经在末尾就不动"的短路优化 —— <c>Children.IndexOf</c> 是 O(n)，
    /// 而 Remove + Add 也只是 O(n)，省不下什么，却多一条"索引判断写错就永远压在下面"
    /// 的出错路径。容器子视图数是个位数，直接挪是更稳妥的选择。
    /// </para>
    /// </summary>
    void EnsureOverlayOnTop(Canvas canvas, Microsoft.UI.Xaml.Controls.Border overlay)
    {
        if (canvas.Children.Contains(overlay)) canvas.Children.Remove(overlay);
        canvas.Children.Add(overlay);

        // 定位归零；尺寸显式跟随画布 —— Canvas 不拉伸子元素，NaN 的空 Border
        // 只会量出自身边框厚度（约 0×0），叠加层会整个不可见（实机踩到）。
        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(overlay, 0d);
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(overlay, 0d);
        SyncOverlaySize(canvas);
    }

    /// <summary>
    /// 把框架的 Brush 转成 WinUI 的<b>填充</b>用 Brush（支持全部四种形态）。
    ///
    /// <para>
    /// 与描边分成两个入口，是因为两者的能力在本平台<b>并不相同</b> ——
    /// 见 <see cref="ToWinUIStrokeBrush"/>。渐变的几何直接搬
    /// （WinUI 的坐标模型与 Mxui 同构），不需要任何投影换算。
    /// </para>
    ///
    /// <para>
    /// <c>internal</c> 而非 <c>private</c>：窗口的填充出口（WindowHandler）也走这一个方法，
    /// 让"窗口背景"与"容器背景"共用同一份四形态转换 —— 否则两处各写一份必然漂移
    /// （贴图就是在这一轮被发现窗口侧漏了分支）。
    /// </para>
    /// </summary>
    internal static Microsoft.UI.Xaml.Media.Brush? ToWinUIFillBrush(Brush? brush) => brush switch
    {
        SolidColorBrush solid => new Microsoft.UI.Xaml.Media.SolidColorBrush(
            Windows.UI.Color.FromArgb(solid.Color.A, solid.Color.R, solid.Color.G, solid.Color.B)),
        LinearGradientBrush gradient => CreateGradientBrush(gradient),
        RadialGradientBrush radial => CreateRadialGradientBrush(radial),
        ImageBrush image => CreateImageBrush(image),
        // 认不出的形态降级为不画。
        _ => null,
    };

    /// <summary>
    /// 把框架的 Brush 转成 WinUI 的<b>描边</b>用 Brush。
    ///
    /// <para>
    /// <b>与填充的唯一差别：贴图返回 <c>null</c></b>（即不画边框）。
    /// WinUI 的 <c>Border.BorderBrush</c> 技术上接受任何 Brush（包括 <c>ImageBrush</c>），
    /// 但那会把图像拉伸填进边框带，得到一种"图像边框"的外观 ——
    /// 而其余七个平台都没有对应语义（CSS 与原生九条路里都不存在
    /// "贴图沿边框走一圈"这个概念，与径向渐变描边属于同一类问题）。
    /// 与其让 WinUI 单独长出一种别处没有的边框长相，不如统一"不做"。
    /// </para>
    ///
    /// <para>
    /// <b>渐变描边在本平台是支持的</b>（含径向），这一点与 GTK 不同 ——
    /// GTK 那边径向渐变会被 <c>border-image</c> 的 slice 语义压成一圈纯色（已实测），
    /// WinUI 走原生 Brush 没有这个问题，所以没必要跟着降级。
    /// </para>
    /// </summary>
    static Microsoft.UI.Xaml.Media.Brush? ToWinUIStrokeBrush(Brush? brush)
        => brush is ImageBrush ? null : ToWinUIFillBrush(brush);

    /// <summary>
    /// 把贴图画笔转成 WinUI 的 <c>ImageBrush</c>。
    ///
    /// <para>
    /// <b>为什么全限定写 <c>Microsoft.UI.Xaml.Media.ImageBrush</c></b>：
    /// 本文件已经 <c>using Microsoft.UI.Xaml.Media;</c>，而那个命名空间里有一个同名类型，
    /// 简写会直接 CS0104 二义性报错。好在这是<b>编译期</b>错误而不是静默遮蔽 ——
    /// 写错名字不会悄悄用成 WinUI 那个，只是编不过。
    /// </para>
    ///
    /// <para>
    /// <b>三种来源形态都支持</b>：<c>Path</c> 直接用，内存态（<c>Bytes</c> / <c>Stream</c>）
    /// 先落临时文件 —— 展开见 <see cref="CreateBitmapImage"/>。
    /// </para>
    /// </summary>
    static Microsoft.UI.Xaml.Media.Brush? CreateImageBrush(ImageBrush brush)
    {
        var bitmap = CreateBitmapImage(brush);
        if (bitmap is null) return null;

        return new Microsoft.UI.Xaml.Media.ImageBrush
        {
            ImageSource = bitmap,
            Stretch = ToWinUIStretch(brush.Stretch),
        };
    }

    /// <summary>
    /// 把贴图来源转成 <c>BitmapImage</c>；拼不出可加载的 URI 时返回 <c>null</c>（降级不画）。
    ///
    /// <para>
    /// <b>三种来源形态都支持</b>（内存态来源由阶段四补上），收敛方式是<b>落临时文件</b>：
    /// WinUI 的 <c>BitmapImage</c> 收流只能走 <c>SetSourceAsync</c>（异步），
    /// 而属性映射是<b>同步</b>路径 —— 在这里阻塞等待会把 UI 线程置于死锁风险中
    ///（映射往往发生在布局过程中）。落成文件之后，内存态来源就与 <c>Path</c> 形态一模一样：
    /// 一条普通 URI，<b>同步</b>可用。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>不要自己删那个临时文件</b>：GTK 侧实测证明"首帧之前删掉 = 静默不画"，
    /// 这里按同一套规则处理。寿命与降级规则由 <see cref="ImageBytes"/> 负责。
    /// </para>
    /// </summary>
    static Microsoft.UI.Xaml.Media.Imaging.BitmapImage? CreateBitmapImage(ImageBrush brush)
    {
        // Path 形态：交给 ImageUris 换成<b>绝对</b> URI。
        // 绝对路径（C:\a.png）在那里会被解释成 file:///C:/a.png；相对路径按桌面语义
        //（相对当前工作目录）补全 —— 与 GTK / WinForms 把路径直接交给原生文件 API 一致。
        //
        // 资源名形态（ImageSource.Asset）走同一个入口：ToLocalFilePath 对 Path 原样返回、
        // 对资源名按桌面约定（资源根 = 可执行文件目录）换算成绝对路径，所以两种形态在这里合一。
        // ⚠️ 不能让相对 Uri 走到 UriSource —— 它是 WinRT 属性，收相对 URI 会<b>当场抛</b>
        // E_INVALIDARG（"…不是有效的绝对 URI"）；"相对于应用基址解析"这回事并不存在。
        if (brush.Source.ToLocalFilePath() is { Length: > 0 } path)
        {
            // 拼不出可加载的 URI（文件不存在 / 非法路径）→ 当"来源失效"降级不画。
            if (!ImageUris.TryCreateSourceUri(path, out var brushUri)) return null;

            return new Microsoft.UI.Xaml.Media.Imaging.BitmapImage
            {
                UriSource = brushUri,
            };
        }

        // 内存态形态：落临时文件 → 绝对 URI。
        // 这里刻意用 Absolute 而不是 RelativeOrAbsolute：这条路径一定是绝对的，
        // 写成相对语义会静默解析到"应用基址下的一个不存在的文件"，属于最难查的一类失败。
        string? file = ImageBytes.ToTempFile(ImageBytes.Of(brush.Source));
        if (file is null) return null;

        return new Microsoft.UI.Xaml.Media.Imaging.BitmapImage
        {
            UriSource = new System.Uri(file, System.UriKind.Absolute),
        };
    }

    /// <summary>
    /// 把 Mxui 的缩放语义映射到 WinUI 的 <c>Stretch</c>。
    ///
    /// <para>
    /// 这四个成员是<b>一一对应</b>的 —— 当初给 <see cref="ImageStretch"/> 选名字时
    /// 就是照着这套业界通用的语义取的，所以这里是一次零歧义的直译。
    /// </para>
    /// </summary>
    static Microsoft.UI.Xaml.Media.Stretch ToWinUIStretch(ImageStretch stretch) => stretch switch
    {
        ImageStretch.None => Microsoft.UI.Xaml.Media.Stretch.None,
        ImageStretch.Fill => Microsoft.UI.Xaml.Media.Stretch.Fill,
        ImageStretch.Uniform => Microsoft.UI.Xaml.Media.Stretch.Uniform,
        // UniformToFill 与未定义值（构造期已拒绝）都落在这里。
        _ => Microsoft.UI.Xaml.Media.Stretch.UniformToFill,
    };

    /// <summary>
    /// 容器的属性映射。<see cref="IBorder"/> 的三个键注册在这里而非全局 <c>ViewMapper</c>
    /// —— 理由见 WinForms 同名成员的注释（边框只对容器有意义）。
    /// </summary>
    public static IPropertyMapper<IPanel, IPanelHandler> PanelMapper = new PropertyMapper<IPanel, IPanelHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IView.Width)] = MapWidth,
        [nameof(IView.Height)] = MapHeight,
        [nameof(IBorder.BorderThickness)] = MapBorder,
        [nameof(IBorder.BorderBrush)] = MapBorder,
        [nameof(IBorder.CornerRadius)] = MapBorder,
    };

    /// <summary>把当前三个边框值一次性转交给平台侧（三个键共用一个处理函数）。</summary>
    static void MapBorder(IPanelHandler viewHandler, IPanel virtualView)
    {
        if (viewHandler is not IBorderSetter setter) return;
        if (virtualView is not IBorder border) return;
        setter.SetBorder(border.BorderThickness, border.BorderBrush, border.CornerRadius);
    }

    public static ICommandMapper<IPanel, IPanelHandler> PanelCommandMapper = new CommandMapper<IPanel, IPanelHandler>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.Add] = MapAdd,
        [LayoutCommands.Insert] = MapAdd,
        [LayoutCommands.Remove] = MapRemove,
        [LayoutCommands.Clear] = MapClear,
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<Canvas> CreatePlatformElement()
    {
        var canvas = new Canvas();
        return new PlatformView<Canvas>(canvas, nint.Zero, default!);
    }

    protected override void ConnectHandler(IPanel virtualView, PlatformView<Canvas> platformView)
    {
        if (platformView.View is not { } canvas) return;
        _sizeHandler = OnCanvasSizeChanged;
        canvas.SizeChanged += _sizeHandler;
        _cursor = new WinUICursor(canvas);

        if (virtualView is IPointerTarget pv)
        {
            _pointerInput = new WinUIPointerInput(canvas, args =>
            {
                MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
                switch (args.Phase)
                {
                    case PointerPhase.Pressed: pv.OnPointerPressed(args); break;
                    case PointerPhase.Moved: pv.OnPointerMoved(args); break;
                    case PointerPhase.Released: pv.OnPointerReleased(args); break;
                    case PointerPhase.Entered: pv.OnPointerEntered(args); break;
                    case PointerPhase.Exited: pv.OnPointerExited(args); break;
                    case PointerPhase.WheelChanged: pv.OnPointerWheelChanged(args); break;
                    case PointerPhase.Cancelled: pv.OnPointerCancelled(args); break;
                }
            });
        }
    }

    private WinUIPointerInput? _pointerInput;

    void OnCanvasSizeChanged(object sender, Microsoft.UI.Xaml.SizeChangedEventArgs args)
    {
        if (sender is not Canvas canvas) return;
        SyncOverlaySize(canvas);
        // 裁剪矩形是显式几何、不会跟着尺寸走，所以尺寸一变必须重设一次。
        // SizeChanged 是权威时机：ActualWidth/Height 到这里才更新完。
        ApplyClipToBounds(canvas);
    }

    /// <summary>
    /// 把两个叠加层的显式尺寸对齐到画布当前实际尺寸。没有叠加层时是无操作。
    /// </summary>
    void SyncOverlaySize(Canvas canvas)
    {
        double w = canvas.ActualWidth;
        double h = canvas.ActualHeight;

        if (_backgroundOverlay is { } bg)
        {
            if (bg.Width != w) bg.Width = w;
            if (bg.Height != h) bg.Height = h;
        }

        if (_borderOverlay is { } border)
        {
            if (border.Width != w) border.Width = w;
            if (border.Height != h) border.Height = h;
        }
    }

    protected override void DisconnectHandler(IPanel virtualView, PlatformView<Canvas> platformView)
    {
        if (platformView.View is { } canvas)
        {
            if (_sizeHandler is not null) canvas.SizeChanged -= _sizeHandler;
        }
        _pointerInput?.Dispose(); _pointerInput = null;
        _sizeHandler = null;
        _cursor?.Dispose();
        _cursor = null;

        platformView.View?.Children.Clear();

        // 裁剪状态一并复位：画布会被复用，剪裁矩形是显式几何，留着它会让下一个视图
        // 带着上一轮的裁剪；_clipToBounds 归零才会让默认的 true 重新写下去。
        if (platformView.View is { } host) host.Clip = null;
        _clipToBounds = null;

        _borderOverlay = null;
        _backgroundOverlay = null;
        _background = null;
        _cornerRadius = CornerRadius.Zero;
    }

    // WinUI 的 FrameworkElement.Width / Height 初值是 NaN，而任何与 NaN 的比较
    // （包括 Math.Abs(NaN - x) > 1e-6）结果都是 false。只用 epsilon 判断会跳过首次赋值，
    // 容器尺寸因此一直没落到平台上（也连带影响窗口客户区的回写）。NaN 必须先单独判掉。
    static bool SizeDiffers(double current, double target) =>
        double.IsNaN(current) || Math.Abs(current - target) > 1e-6;

    static void MapWidth(IPanelHandler viewHandler, IPanel virtualView)
    {
        var canvas = viewHandler.PlatformView?.View;
        if (canvas is null || virtualView is null) return;
        double w = virtualView.Width;
        if (SizeDiffers(canvas.Width, w)) canvas.Width = w;
    }

    static void MapHeight(IPanelHandler viewHandler, IPanel virtualView)
    {
        var canvas = viewHandler.PlatformView?.View;
        if (canvas is null || virtualView is null) return;
        double h = virtualView.Height;
        if (SizeDiffers(canvas.Height, h)) canvas.Height = h;
    }

    /// <summary>
    /// 挂载子视图到 Core 指定的位置。
    ///
    /// <para>
    /// WinUI 的 <c>Canvas.Children</c> 是 <c>UIElementCollection</c>，<b>后加的画在上面</b>，
    /// 且提供 <c>Insert(index, element)</c> —— 正好与 Core 的 <c>Children</c> 顺序语义一致，
    /// 所以直接按索引插入即可，不需要"先 Add 再挪位"。
    /// </para>
    ///
    /// <para>
    /// 注意 WinUI 有独立的 <c>Canvas.ZIndex</c> 附加属性，但本框架<b>刻意不使用</b>：
    /// 一旦引入它，"集合顺序"与"ZIndex"就变成两个真相来源。
    /// 顺序即层次是唯一规则，详见 <see cref="LayoutCommands.Insert"/>。
    /// </para>
    /// </summary>
    static void MapAdd(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var canvas = viewHandler.PlatformView?.View;
        if (canvas is null) return;
        if (change.Child.Handler?.PlatformView?.View is not UIElement child) return;

        // 底层填充叠加层占据 Children[0]（按需存在），Core 的索引要整体 +1 才能对上。
        int offset = 0;
        if (viewHandler is PanelHandler bgHost && bgHost._backgroundOverlay is { } bottom)
            offset = canvas.Children.Contains(bottom) ? 1 : 0;

        // index < 0 表示"追加到末尾"。越界也要退回 Add —— Core 与平台的索引在极短时间内
        // 可能因为批量操作而暂时不一致，宁可按"追加"处理（视觉上错一层）也不要抛异常打断整趟布局。
        if (change.Index >= 0 && change.Index + offset <= canvas.Children.Count)
            canvas.Children.Insert(change.Index + offset, child);
        else
            canvas.Children.Add(child);

        // 插入可能把叠加层顶离自己的位置，插完各自归位：
        // 填充画在内容之下、描边画在内容之上是硬约束（见 SetBorder 的注释）。
        if (viewHandler is PanelHandler handler)
        {
            if (handler._backgroundOverlay is { } bgOverlay)
                handler.EnsureOverlayAtBottom(canvas, bgOverlay);
            if (handler._borderOverlay is { } overlay)
                handler.EnsureOverlayOnTop(canvas, overlay);
        }
    }

    static void MapRemove(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (change.Child.Handler?.PlatformView?.View is not UIElement child) return;
        var canvas = viewHandler.PlatformView?.View;
        if (canvas is null) return;

        canvas.Children.Remove(child);

        if (viewHandler is PanelHandler handler)
        {
            if (handler._backgroundOverlay is { } bgOverlay)
                handler.EnsureOverlayAtBottom(canvas, bgOverlay);
            if (handler._borderOverlay is { } overlay)
                handler.EnsureOverlayOnTop(canvas, overlay);
        }
    }

    static void MapClear(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        var canvas = viewHandler.PlatformView?.View;
        if (canvas is null) return;

        // Children.Clear() 会把叠加层一起清掉 —— 清完按需重建，否则填充/边框会永久消失。
        canvas.Children.Clear();
        if (viewHandler is PanelHandler handler)
        {
            if (handler._backgroundOverlay is { } bgOverlay)
                handler.EnsureOverlayAtBottom(canvas, bgOverlay);
            if (handler._borderOverlay is { } overlay)
                handler.EnsureOverlayOnTop(canvas, overlay);
        }
    }

    static void MapSetFrame(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not Rect rect) return;
        var canvas = viewHandler.PlatformView?.View;
        if (canvas is null) return;

        // 位置和尺寸都要落。
        //
        // 容器在 Core 里同样也是"别人的子视图"（Canvas 嵌在 Grid 格子里、StackPanel 嵌在 Panel 里……），
        // 所以它自己也需要被摆到父容器给的位置上。Core 传来的 rect 就是「相对父容器」的坐标 ——
        // 与 WinForms 的 panel.Location、Android 的 LayoutParams.LeftMargin 同源。
        // 之前这里只设 Width/Height，容器永远停在 (0,0)，
        // 它内部那些绝对定位的子视图就整体偏移了 —— 表现为"以窗口而不是画布为参考系"。
        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(canvas, rect.X);
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(canvas, rect.Y);

        if (SizeDiffers(canvas.Width, rect.Width)) canvas.Width = rect.Width;
        if (SizeDiffers(canvas.Height, rect.Height)) canvas.Height = rect.Height;

        // 同一次布局里顺手把裁剪矩形也对一次。
        // 它在 SizeChanged 那趟也会被重设（那是权威时机，Actual* 到那时才更新），
        // 这里多确认一次是为了"窗口尺寸刚变、SizeChanged 还没到"的中间态不出现旧裁剪。
        // 尺寸还没落定时 ApplyClipToBounds 自己会跳过，所以这里不必再判。
        if (viewHandler is PanelHandler clipHost) clipHost.ApplyClipToBounds(canvas);
    }

}
