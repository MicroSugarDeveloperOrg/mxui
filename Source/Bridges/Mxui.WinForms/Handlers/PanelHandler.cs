using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using IPanelHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPanel, MicroSugar.Mxui.PlatformView<System.Windows.Forms.Panel>>;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// 容器的 WinForms 实现。
///
/// Core 完成布局计算后，平台侧只需要：
/// 1. 提供一个 Panel 作为容器；
/// 2. 按命令增删子控件；
/// 3. 把 SetFrame 转换为 Location + Size。
/// </summary>
public class PanelHandler : ViewHandler<IPanel, PlatformView<Panel>>, IPanelHandler, IBackgroundSetter, IBorderSetter, IClipBoundsSetter, ICursorSetter, IPointerLocker
{
    public PanelHandler() : base(PanelMapper, PanelCommandMapper) { }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 WinForms 落地：<b>两个方向都是无操作</b>。
    ///
    /// <para>
    /// <b><c>true</c> 为什么不用做</b>：WinForms 的容器<b>本来就在裁</b> ——
    /// 子控件是真正的 HWND，Win32 会把子窗口裁到父窗口的客户区。
    /// 探针实测（父容器 180x140、子控件 120x100 摆在 (120,100)，右/下各越界 60/40），
    /// 判据用 <c>GetClipBox(GetDC(child.Handle))</c>：
    /// 普通 <c>Panel</c> 拿到的可绘制区是 <b>60x40</b>；
    /// 父设了 <c>Region = rect(0,0,90,140)</c> 时子控件是 <b>0x0</b>（被整个裁掉）；
    /// 子控件直接挂在 <c>Form</c> 上则是 120x100（说明裁剪来自容器、不是别处）；
    /// 容器套容器时<b>每一层各按自己的客户区裁</b>。
    /// </para>
    ///
    /// <para>
    /// <b><c>false</c> 为什么做不到（本平台唯一的硬缺口）</b>：
    /// 这是操作系统的机制，不是 WinForms 少给了一个属性 —— 想"让越界可见"只能放弃
    /// 原生子控件改全自绘，那会丢掉原生控件的观感与输入行为，与本框架
    /// "原生映射保留原生观感"的立场冲突。
    /// 所以本桥<b>如实声明能力、如实降级</b>，而不是假装做了或抛异常。
    /// 框架侧的立场与之配套：<see cref="IView.ClipToBounds"/> 默认就是 <c>true</c>，
    /// 于是"八平台语义一致"这件事不依赖 WinForms 能关掉裁剪。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>量 WinForms 的裁剪只能用 <c>GetClipBox</c></b>：<c>Graphics.VisibleClipBounds</c>
    /// 在这里会骗人 —— 上面四种情形它一律报 120x100（看起来"没裁"），与 <c>GetClipBox</c>
    /// 的结论完全相反。这条是本仓实测出来的，别再走一遍弯路。
    /// </para>
    ///
    /// <para>
    /// <b>附带白捡的能力（刻意留着不用）</b>：<c>Control.Region</c> 不但能裁<b>任意形状</b>、
    /// 而且会一起裁子控件（上面那个 0x0 的实测就是证据）—— 这是 WinForms 上做圆角/异形裁剪的
    /// 现成机制。本属性刻意不用它：<c>true</c> 已经免费成立，而用 <c>Region</c> 去实现
    /// <c>false</c> 是方向反了（它只能裁得更小，不能"取消裁剪"）。
    /// 留作将来"形状裁剪"类能力的落点。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // 两个方向都无事可做：true 是既成事实，false 是操作系统层面做不到。
        //
        // 保留这个**空实现**是故意的 —— 它让"本桥考虑过这件事"在类型层面可查
        //（实现处有这段说明），而不是让读者去猜"是忘了实现，还是不需要实现"。
        // 这也正是 IClipBoundsSetter 用能力接口而不是"缺键即不支持"的理由：
        // 能力接口能区分"没声明"与"声明了但降级"。
    }

    // 最近一次下发的光标形状。
    CursorShape? _cursor;

    /// <summary>
    /// <see cref="IView.Cursor"/> 的 WinForms 落地：<see cref="Control.Cursor"/>。
    ///
    /// <para>
    /// <b>本平台支持全部 <see cref="CursorShape"/> 成员</b>：<see cref="Cursors"/> 提供
    /// 箭头、I-beam、等待、十字、四向/双向调整大小、禁止、手形、帮助、上箭头等全套光标。
    /// </para>
    /// </summary>
    void ICursorSetter.SetCursor(CursorShape shape)
    {
        if (_cursor == shape) return;
        _cursor = shape;

        if (PlatformView?.View is { } panel)
            panel.Cursor = MapCursor(shape);
    }

    // Standard hidden cursor: a fully transparent 1x1 cursor, so the pointer reappears on its own when it leaves the control.
    static readonly Lazy<Cursor> s_blankCursor = new(static () => { using var bitmap = new System.Drawing.Bitmap(1, 1); return new Cursor(bitmap.GetHicon()); });
    internal static Cursor MapCursor(CursorShape shape) => shape switch
    {
        CursorShape.None => s_blankCursor.Value,
        CursorShape.Default => Cursors.Default,
        CursorShape.Arrow => Cursors.Arrow,
        CursorShape.IBeam => Cursors.IBeam,
        CursorShape.Wait => Cursors.WaitCursor,
        CursorShape.Cross => Cursors.Cross,
        CursorShape.SizeUpDown => Cursors.SizeNS,
        CursorShape.SizeLeftRight => Cursors.SizeWE,
        CursorShape.SizeNorthWestSouthEast => Cursors.SizeNWSE,
        CursorShape.SizeNorthEastSouthWest => Cursors.SizeNESW,
        CursorShape.SizeAll => Cursors.SizeAll,
        CursorShape.No => Cursors.No,
        CursorShape.Hand => Cursors.Hand,
        CursorShape.Help => Cursors.Help,
        CursorShape.UpArrow => Cursors.UpArrow,
        _ => Cursors.Default,
    };

    // 指针锁定状态。LockPointer / UnlockPointer 之间缓存，IsPointerLocked 直接读它。
    bool _isPointerLocked;

    /// <summary>
    /// <see cref="IPointerLocker"/> 的 WinForms 落地：<c>Cursor.Clip</c> 把指针限制在面板屏幕矩形内，
    /// <c>Cursor.Hide()</c> 隐藏光标。
    /// </summary>
    public void LockPointer()
    {
        if (PlatformView?.View is not { } panel) return;
        var rect = panel.RectangleToScreen(panel.ClientRectangle);
        Cursor.Clip = rect;
        Cursor.Hide();
        _isPointerLocked = true;
        PointerLockChanged?.Invoke(this, EventArgs.Empty);
    }

    public void UnlockPointer()
    {
        Cursor.Clip = System.Drawing.Rectangle.Empty;
        Cursor.Show();
        _isPointerLocked = false;
        PointerLockChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool IsPointerLocked => _isPointerLocked;

    public event EventHandler? PointerLockChanged;

    // —— 全局指针监控 ——
    // 本 Handler **不再**实现轮询（旧的 IPointerPoller 已退役）。
    // 读"指针此刻在屏幕哪儿、按着什么键"是操作系统级事实，与有没有视图无关，
    // 挂在视图 Handler 上等于"读全局事实要先找个视图借道"——
    // 现在它走应用级平台服务通道：Mxui.WinForms/PointerMonitorProvider.cs，
    // 由宿主用 .UsePointerMonitor<PointerMonitorProvider>() 注册。
    // 本 Handler 只负责"事件通道"：指针事件到达时喂 PointerStateService（视图本地坐标）。

    // 最近一次下发的填充。渐变必须在 Paint 里现算，所以得留着 ——
    // 属性变更、布局尺寸、绘制是三个不同的时刻，属性先到、尺寸后到、绘制最后到。
    MicroSugar.Mxui.Media.Brush? _background;

    // 贴图的解码 + 单条目记忆。挂在这里而不是做成全局缓存：一个容器同一时刻
    // 只有一个 Background，所以"记住上一次那一张"就够了，没有增长/淘汰要管。
    readonly ImagePainter _image = new();

    // 当前贴图是否走自绘。两档原生档（Fill / Uniform，且无圆角）为 false ——
    // 那时由 Form/Panel 自己的 OnPaintBackground 画，我们不插手。
    // 收成一个字段而不是每次现算：SetBackground 与 SetBorder 都会来问"要不要自绘",
    // 现算就得把"解码成功没有"这件事也重复判断一遍。
    bool _imageSelfDraw;

    // 最近一次下发的边框（厚度 + 画笔 + 圆角）。与 _background 同理：
    // 同一根 Paint 回调要同时画填充与描边，两者都得在这一刻还拿得到。
    Thickness _borderThickness = Thickness.Zero;
    MicroSugar.Mxui.Media.Brush? _borderBrush;
    CornerRadius _cornerRadius = CornerRadius.Zero;

    // 挂在平台控件上的重绘回调。填充（渐变）或边框任一需要自绘就装上，两者都不需要时摘掉 ——
    // 留着它会让纯色无边框容器每帧都白跑一遍 Paint。
    PaintEventHandler? _paintHandler;

    /// <summary>
    /// <see cref="IView.Background"/> 的 WinForms 落地。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— 圆角为 0 时直接写 <c>Panel.BackColor</c>
    /// （WinForms 的 BackColor 原生支持 alpha，要真正半透明还需 AllowTransparency，
    /// 那会连带影响子控件绘制，属于使用者的选择，这里如实透传不做额外处理 ——
    /// 平台能力的边界由平台决定，框架不假装支持）；
    /// <b>圆角非 0 时改走 Paint 自绘</b>（<c>BackColor</c> 是矩形通道，见
    /// <see cref="NeedsRoundedFill"/>），底色清成透明防矩形透出。</item>
    /// <item><see cref="LinearGradientBrush"/> —— 挂 <c>Paint</c> 事件，用 GDI+ 画
    /// （几何与色标见 <see cref="GradientPainter"/>；轴线上那两个像素端点来自
    /// <see cref="LinearGradientProjection.AxisStart"/> / <see cref="LinearGradientProjection.AxisEnd"/>）。
    /// 同时把底色清成 <c>Color.Transparent</c>：与 CSS 那三个平台的
    /// <c>background-color: transparent</c> 同义，让带 alpha 的色标跟<b>下层</b>混色，
    /// 而不是跟自己的默认底色混（WinForms 实测：Panel 接受透明底色，且父容器确实会透出来）。</item>
    /// <item><see cref="RadialGradientBrush"/> —— 同样挂 <c>Paint</c> 事件，
    /// 但用的是 GDI+ 的 <c>PathGradientBrush</c>（<b>近似</b>，不是精确复刻）：
    /// GDI+ 没有真正的径向渐变画笔，只有"边界向内收敛到一点"这个模型。
    /// 圆心 / 半径 / 多色标都对，<b>焦点（<c>Origin</c>）只能用 <c>FocusScales</c> 近似</b>。
    /// 详见 <see cref="GradientPainter.CreateBrush(RadialGradientBrush, Size)"/> 的注释。</item>
    /// <item><see cref="ImageBrush"/> —— <b>视 <see cref="ImageStretch"/> 分两条路</b>
    /// （路由判据与实测依据见 <see cref="ImagePainter.CanUseNativeLayout"/>）：
    /// <see cref="ImageStretch.Fill"/> / <see cref="ImageStretch.Uniform"/> 交给原生的
    /// <c>BackgroundImage</c> + <c>BackgroundImageLayout</c>（零换算）；
    /// <see cref="ImageStretch.None"/> / <see cref="ImageStretch.UniformToFill"/>
    /// <b>以及圆角非 0 的任意档</b>改走 <c>Paint</c> 自绘
    /// —— 原生档两处做不到的事：没有 cover 语义、且不认圆角。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>参数类型为什么写全名</b>：WinForms 的隐式 using 带来了 <c>System.Drawing</c>，
    /// 那里也有一个 <c>Brush</c>，与 <c>MicroSugar.Mxui.Media.Brush</c> 构成 CS0104 二义。
    /// 而 <c>using MicroSugar.Mxui.Media;</c> 又不能省 —— <c>TryGetSolid</c> 是那个命名空间下的扩展方法。
    /// 所以在这里显式写全名，与文件里已有的 <c>System.Drawing.Color</c> 写法保持一致。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(MicroSugar.Mxui.Media.Brush? brush)
    {
        if (PlatformView?.View is not { } panel) return;
        _background = brush;

        if (brush is ImageBrush image)
        {
            ApplyImage(panel, image);
            return;
        }

        // 从贴图切走时必须撤下原生背景图 —— 否则上一张图会留在控件上，
        // 与新的纯色/渐变叠在一起（背景图是平台自己画的，我们的绘制只会盖住一部分）。
        if (panel.BackgroundImage is not null) panel.BackgroundImage = null;
        _imageSelfDraw = false;

        if (IsGradient(brush))
        {
            // 底色清成透明（而不是留着系统默认底色）—— Color.Transparent 会让父容器透出来，
            // 这正是 CSS 平台那句 background-color: transparent 在 WinForms 上的等价物。
            if (panel.BackColor != System.Drawing.Color.Transparent)
                panel.BackColor = System.Drawing.Color.Transparent;

            // 渐变要自绘，但边框可能同时也要自绘 —— 装回调的判据收在 SyncPaintHandler 里，
            // 避免两处各装一次（会装成两个委托，卸载时只摘一个）。
            SyncPaintHandler(panel);

            // 只换了 Brush、尺寸没变时，系统不会有任何重绘事件 —— 得自己排一次。
            panel.Invalidate();
            return;
        }

        // 纯色 / 不干预 / 认不出的形态：先重算自绘需求，再交回原生属性。
        // 注意这里要重算而不是直接 DetachPaint —— 边框可能仍需要这根回调。
        SyncPaintHandler(panel);

        // 圆角非 0 时纯色也不能走 BackColor —— 那是矩形通道，画不出圆角，
        // 必须留在 Paint 里用 GraphicsPath 自绘（与渐变同一条路）。
        // 底色清成透明，否则矩形底色会从圆角外面透出来。
        if (NeedsRoundedFill())
        {
            if (panel.BackColor != System.Drawing.Color.Transparent)
                panel.BackColor = System.Drawing.Color.Transparent;
            panel.Invalidate();
            return;
        }

        if (!brush.TryGetSolid(out var c))
        {
            // null（不干预）与"本平台画不了的形态"收敛到同一个动作：把底色清成透明。
            //
            // <b>为什么不能用 ResetBackColor（2026-09-15 修，实机踩到）</b>：
            // WinForms 的 BackColor 是<b>值继承</b> —— 子控件没显式设色时，读回父容器的
            // BackColor 并用它把自己整个填满。这是"盖住"，不是"透出"。
            // 而窗口渐变恰好要把 Form.BackColor 设成渐变首色（防闪，见 WindowHandler），
            // 于是"铺满窗口且没设背景的 Grid"就成了渐变的整块遮罩 —— 用户看到的就是
            // 均匀的首色，渐变完全消失（实测：把 Form.BackColor 手动改成亮绿后，
            // 无背景容器内部采样出 (0,255,0)，而它外面才是自绘渐变）。
            //
            // 另外 7 个平台的"容器不干预"都是透明（GTK/Wasm 无 CSS 背景、
            // Android View 无背景、iOS/macOS 无底色、WinUI Panel 无 Background），
            // 只有 WinForms 的继承语义不一样 —— 这里必须显式对齐成透明，
            // 否则"窗口渐变 + 默认容器"这个最普通的组合只在 WinForms 上失效。
            //
            // 默认外观不会因此回归：Form 的默认背景是 Control 灰白，
            // 容器透明会透出它 —— 与"容器继承灰白"的视觉效果完全一致；
            // 只有当父层真的画了东西（渐变）时，透明才让它透出来。
            if (panel.BackColor != System.Drawing.Color.Transparent)
                panel.BackColor = System.Drawing.Color.Transparent;
            return;
        }

        var winFormsColor = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);
        if (panel.BackColor != winFormsColor) panel.BackColor = winFormsColor;
    }

    /// <summary>
    /// <see cref="ImageBrush"/> 的落地：按 <see cref="ImagePainter.CanUseNativeLayout"/>
    /// 的路由决定交给原生还是自绘。
    ///
    /// <para>
    /// <b>三条出口都做同一件事：把自绘状态算准、把重绘排上</b>。
    /// 之所以不能只在"该自绘"的分支里做，是因为这里可能是从"上一张自绘图"切过来的
    /// —— 那时回调已经装着，必须让它按新状态重画，而不是继续按旧的缓存重画。
    /// </para>
    ///
    /// <para>
    /// <b>解码失败与"本平台画不了"收敛到同一个动作</b>：撤下原生背景图 + 底色清透明。
    /// 两者在使用者眼里没有区别（都是"这个填充在本平台没有视觉效果"），
    /// 而 <see cref="ImagePainter.TryGet"/> 已经保证这种情况不抛异常。
    /// </para>
    /// </summary>
    void ApplyImage(Panel panel, ImageBrush image)
    {
        if (!_image.TryGet(image.Source, out var bitmap, out _))
        {
            // 解不出来：什么都不画。不能留旧的原生背景图（那是另一张图了）。
            panel.BackgroundImage = null;
            _imageSelfDraw = false;

            if (panel.BackColor != System.Drawing.Color.Transparent)
                panel.BackColor = System.Drawing.Color.Transparent;

            SyncPaintHandler(panel);
            panel.Invalidate();
            return;
        }

        // 底色一律清透明：贴图没有"背景色"这一层，未被子图覆盖的区域（Uniform 的留白、
        // 带 alpha 的 PNG）应当透出父容器 —— 与 CSS 平台的 background-color 缺省语义一致。
        // 这也是 NeedsRoundedFill 之外，纯色通道必须让位给自绘的又一处原因。
        if (panel.BackColor != System.Drawing.Color.Transparent)
            panel.BackColor = System.Drawing.Color.Transparent;

        _imageSelfDraw = !ImagePainter.CanUseNativeLayout(image, _cornerRadius);

        if (_imageSelfDraw)
        {
            panel.BackgroundImage = null;
        }
        else
        {
            // 原生档：枚举先写、图后写。反过来的话，那一刻控件按"上一档的布局"渲染新图，
            // 会产生一次可见的错误中间态（例如从 Zoom 切到 Stretch 时先闪一帧居中图）。
            panel.BackgroundImageLayout = ImagePainter.ToNativeLayout(image.Stretch);
            if (!ReferenceEquals(panel.BackgroundImage, bitmap)) panel.BackgroundImage = bitmap;
        }

        SyncPaintHandler(panel);

        // 换图时尺寸没变、系统不会自己产生重绘事件 —— 得自己排一次。
        panel.Invalidate();
    }

    /// <summary>
    /// <see cref="IBorder.BorderBrush"/> 的 WinForms 落地。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— GDI+ 的 <c>Pen</c>。
    /// 矩形与圆角分别在 <see cref="OnPanelPaint"/> 里用 <c>DrawRectangle</c> /
    /// <c>DrawPath</c> 落地。</item>
    /// <item><see cref="LinearGradientBrush"/> —— <b>降级为不画边框</b>。
    /// GDI+ 的 <c>Pen</c> 可以吃 <c>LinearGradientBrush</c>，但"渐变描边"在本框架里
    /// 尚无其他平台可以对照实现（CSS 系要写 <c>border-image</c>，语义与 <c>border</c> 不同），
    /// 先不单方面扩展语义 —— 与各平台"认不出的形态一律降级"的既有做法一致。</item>
    /// <item><c>null</c>（不画）—— 撤下自绘的描边。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么边框也要走自绘而不是 <c>Panel.BorderStyle</c></b>：
    /// WinForms 的 <c>BorderStyle</c> 只给两种固定外观（<c>FixedSingle</c> / <c>Fixed3D</c>），
    /// 前者永远是 1px 的系统色，既设不了颜色也设不了宽度，更画不出圆角。
    /// 四个平台里 WinForms 是唯一"连一个可编程的边框属性都没有"的，
    /// 所以只有它必须全程自绘（与它必须自绘渐变是同一个原因）。
    /// </para>
    ///
    /// <para>
    /// <b>与渐变填充共用一根 Paint 回调</b>：两者都画在客户区上，
    /// 分成两个事件既浪费又会引入"谁先画"的不确定顺序 —— 而 z 序必须是
    /// 填充在下、描边在上（见 <see cref="IBorder"/> 的 z 序说明）。
    /// </para>
    /// </summary>
    void IBorderSetter.SetBorder(Thickness thickness, MicroSugar.Mxui.Media.Brush? brush, CornerRadius cornerRadius)
    {
        if (PlatformView?.View is not { } panel) return;

        _borderThickness = thickness;
        _borderBrush = brush;
        _cornerRadius = cornerRadius;

        // 圆角变了，纯色背景的通道要跟着搬（BackColor ↔ Paint 自绘）——
        // Background 键在基类 ViewMapper 上、CornerRadius 在 PanelMapper 上，
        // 连接时 Background 先执行，此刻看到的 _cornerRadius 还是 0，纯色已经写进了
        // BackColor（矩形通道）。若不在这里补一次重算，圆角填充只会画在矩形底色之上，
        // 四角照样是方块。SetBackground 幂等：通道没变时各分支自己短路。
        ((IBackgroundSetter)this).SetBackground(_background);

        // 边框与填充任一需要自绘，就得保证 Paint 回调装着。
        SyncPaintHandler(panel);
        panel.Invalidate();
    }

    /// <summary>
    /// 按"当前是否需要自绘"装上或摘掉 <c>Paint</c> 回调。
    ///
    /// <para>
    /// 判据是<b>或</b>的关系：渐变填充要自绘；<b>贴图走自绘档时要自绘</b>
    /// （<see cref="ImageStretch.None"/> / <see cref="ImageStretch.UniformToFill"/>，
    /// 或圆角非 0）；纯色边框（且四边等宽）要自绘
    /// （WinForms 没有可编程边框属性）；<b>圆角非 0 且设了背景也要自绘</b>
    /// （<c>BackColor</c> 画不出圆角，填充必须换成 GraphicsPath）。
    /// 都不需要时摘掉回调，避免"纯色无边框容器"每帧白跑。
    /// </para>
    /// </summary>
    void SyncPaintHandler(Panel panel)
    {
        bool needed = IsGradient(_background) || _imageSelfDraw || NeedsRoundedFill() || NeedsBorderPaint();

        if (needed && _paintHandler is null)
        {
            _paintHandler = OnPanelPaint;
            panel.Paint += _paintHandler;
        }
        else if (!needed && _paintHandler is not null)
        {
            DetachPaint(panel);
        }
    }

    /// <summary>
    /// 这个填充是不是"必须走自绘"的渐变形态（线性或径向）。
    ///
    /// <para>
    /// <b>为什么要收成一个判据</b>：本文件里有三处都在问同一个问题
    /// （要不要清透明底色、要不要挂 Paint 回调、绘制时该不该建画笔）——
    /// 每加一种渐变形态就要改三处，漏一处就是"设了背景却什么都不显示"这类静默 bug。
    /// 收在这里之后，新增形态只需要动这一个方法（外加 <see cref="CreateGradientBrush"/>
    /// 与 <see cref="GradientPainter"/> 的重载）。
    /// </para>
    /// <para>
    /// <b>贴图为什么不在这个判据里</b>：渐变的"要不要自绘"只看类型，
    /// 而贴图还要看<b>解码成没成功</b>与<b>缩放档/圆角</b>（见
    /// <see cref="ImagePainter.CanUseNativeLayout"/>），是个有状态的结果，
    /// 所以它走独立的 <c>_imageSelfDraw</c> 字段，而不是塞进这个纯类型判断。
    /// </para>
    /// <para>
    /// <b>参数类型写全名</b>：与 <see cref="IBackgroundSetter.SetBackground"/> 同一个理由 ——
    /// WinForms 的隐式 using 带来了 <c>System.Drawing</c>，那里也有一个 <c>Brush</c>。
    /// </para>
    /// </summary>
    static bool IsGradient(MicroSugar.Mxui.Media.Brush? brush)
        => brush is LinearGradientBrush || brush is RadialGradientBrush;

    /// <summary>
    /// 边框是否需要自绘。<b>没有任何一边非零就不需要</b>（零宽的线画不出来）；
    /// 画笔为 <c>null</c> 或不是纯色也不需要（见 <see cref="IBorderSetter.SetBorder"/> 的支持列表）。
    /// </summary>
    bool NeedsBorderPaint()
    {
        if (_borderBrush is not SolidColorBrush) return false;
        return _borderThickness.Left > 0d || _borderThickness.Top > 0d
            || _borderThickness.Right > 0d || _borderThickness.Bottom > 0d;
    }

    /// <summary>
    /// 填充是否需要按圆角自绘：设了背景且圆角非 0。
    ///
    /// <para>
    /// <b>为什么纯色也要自绘</b>：<c>BackColor</c> 与 <c>FillRectangle</c> 都是矩形通道，
    /// 圆角只有 <c>GraphicsPath</c> 画得出来 —— 与渐变必须自绘是同一个理由，
    /// 判据合在这里让 <see cref="SyncPaintHandler"/> 只看一处。
    /// </para>
    /// </summary>
    bool NeedsRoundedFill() => _background is not null && !_cornerRadius.IsZero;

    /// <summary>
    /// 渐变的绘制。装在 <c>Paint</c> 事件上，而不是靠派生类重写 ——
    /// 派生类只负责开双缓冲（见 <see cref="BufferedPanel"/>），画笔与映射逻辑留在 Handler 里，
    /// 与其它七个平台的分工保持一致。
    ///
    /// <para>
    /// <b>顺序固定为"先填充、后描边"</b>：描边必须压在填充之上，
    /// 否则边框会被渐变盖掉一半（半透明填充时尤其明显）。
    /// 这与 <see cref="IBorder"/> 里定的 z 序是同一条规则。
    /// </para>
    /// </summary>
    void OnPanelPaint(object? sender, PaintEventArgs e)
    {
        if (sender is not Panel panel) return;

        // GDI+ 的形状绘制默认不抗锯齿（SmoothingMode.None），圆弧会走出阶梯锯齿 ——
        // "圆角毛刺"的根源就是它，这里显式打开。轴对齐、整数坐标的直边在 AA 下
        // 仍然逐像素锐利，所以无条件设置不会让矩形快路径变糊。
        // 依赖双缓冲（BufferedPanel）：AA 的逐像素混色直接画屏会闪。
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        PaintFill(panel, e);
        PaintBorder(panel, e);
    }

    void PaintFill(Panel panel, PaintEventArgs e)
    {
        if (_background is null) return;

        var client = panel.ClientSize;

        // 贴图（自绘档）。几何全部来自 ImageProjection —— 这里只做两件 GDI+ 才能做的事：
        // 按圆角收紧裁剪、把图画下去。目标矩形越界是<b>正常情况</b>
        // （UniformToFill 必然溢出），靠裁剪处理，不要去"修正"它。
        if (_imageSelfDraw && _background is ImageBrush image)
        {
            if (client.Width <= 0 || client.Height <= 0) return;   // 还没布局，无从下笔
            if (!_image.TryGet(image.Source, out var bitmap, out _)) return;   // 解不出来：不画

            // 圆角非 0 时按圆角路径裁剪：圆角是"容器形状"，贴图只是填进去的内容，
            // 与纯色/渐变走 FillPath 是同一条规则。不裁的话图会从四角方着冒出来
            // （实测：原生背景图 + 圆角填充，四角 4/4 都露出图像色）。
            System.Drawing.Drawing2D.GraphicsPath? clip = null;
            var savedClip = e.Graphics.Clip;

            if (!_cornerRadius.IsZero)
            {
                // 半径要换成物理像素，与描边路径同一个理由（client 就是物理尺寸）。
                clip = BuildRoundedRectPath(0f, 0f, client.Width, client.Height, Dpi.ToDevice(panel, _cornerRadius));
                e.Graphics.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
            }

            try
            {
                ImagePainter.DrawFill(e.Graphics, panel, bitmap, image);
            }
            finally
            {
                e.Graphics.Clip = savedClip;
                clip?.Dispose();
            }

            return;
        }

        // 圆角非 0：纯色与渐变都改走 FillPath —— BackColor / FillRectangle 是矩形通道，
        // 圆角只有 GraphicsPath 画得出来。半径在 BuildRoundedRectPath 里钳到半宽半高。
        if (!_cornerRadius.IsZero)
        {
            if (client.Width <= 0 || client.Height <= 0) return;   // 还没布局，无从下笔

            // Core 下发的半径是<b>逻辑</b>值，而这里画的是一条<b>物理</b>像素路径
            // （client 就是 ClientSize）—— 不换算的话 150% 下圆角只有设定值的 2/3。
            var radius = Dpi.ToDevice(panel, _cornerRadius);

            // 两种渐变共用同一段"建画笔 → FillPath"的骨架，只有 CreateBrush 的重载不同。
            // 线性收像素端点、径向收像素圆心+半径，几何都在各自的投影里算好。
            var gradientBrush = CreateGradientBrush(_background, client);
            if (gradientBrush is null && IsGradient(_background))
            {
                // 是渐变但画笔建不出来（尺寸退化 / 半径算不出来）—— 跳过，不画。
                return;
            }

            if (gradientBrush is not null)
            {
                var box = new Size(client.Width, client.Height);

                // 径向渐变要先补椭圆之外的末色：PathGradientBrush 的作用域只是那条椭圆，
                // 圆外不会被它覆盖，而其它平台圆外都是末色铺满。必须在 FillPath 之前铺，
                // 否则末色会盖住椭圆边缘那圈已经渐变的像素（出现可见接缝）。
                if (_background is RadialGradientBrush radial)
                {
                    using var clip = BuildRoundedRectPath(0f, 0f, client.Width, client.Height, radius);
                    var saved = e.Graphics.Clip;
                    e.Graphics.SetClip(clip);
                    GradientPainter.FillRemainder(e.Graphics, radial, box);
                    e.Graphics.Clip = saved;
                }

                using (gradientBrush)
                using (var path = BuildRoundedRectPath(0f, 0f, client.Width, client.Height, radius))
                {
                    e.Graphics.FillPath(gradientBrush, path);
                }
                return;
            }

            if (_background.TryGetSolid(out var solid))
            {
                using var solidBrush = new System.Drawing.SolidBrush(
                    System.Drawing.Color.FromArgb(solid.A, solid.R, solid.G, solid.B));
                using var path = BuildRoundedRectPath(0f, 0f, client.Width, client.Height, radius);
                e.Graphics.FillPath(solidBrush, path);
            }
            else
            {
                return;   // 认不出的形态不画（见 IBackgroundSetter 的契约）
            }
            return;
        }

        // 矩形快路径：纯色已经在别处（BackColor）画过了，这里只管渐变。
        //
        // 每次重绘都用"这一刻的尺寸"重算投影：Core 是先设属性、后布局、最后才绘制，
        // 尺寸只有在绘制这一刻才是准的。盒子用 ClientSize 而不是 Size —— 画的是客户区。
        var rectBrush = CreateGradientBrush(_background, client);
        if (rectBrush is null) return;   // 不是渐变、或还没布局（0 尺寸），无从下笔

        // 径向：先补椭圆之外的末色（理由同上面圆角分支 —— 圆外要铺满，且必须先铺）。
        if (_background is RadialGradientBrush radialRect)
        {
            GradientPainter.FillRemainder(e.Graphics, radialRect, new Size(client.Width, client.Height));
        }

        using (rectBrush)
        {
            e.Graphics.FillRectangle(rectBrush, panel.ClientRectangle);
        }
    }

    /// <summary>
    /// 按填充形态造一支 GDI+ 画笔；不是渐变（或几何退化）时返回 <c>null</c>。
    ///
    /// <para>
    /// <b>为什么返回基类 <c>Brush</c></b>：调用方的动作是同一句
    /// <c>FillRectangle</c> / <c>FillPath</c>，不需要知道拿到的是线性还是径向。
    /// 两个 <see cref="GradientPainter"/> 重载已经各自把几何算好了。
    /// </para>
    /// </summary>
    static System.Drawing.Brush? CreateGradientBrush(MicroSugar.Mxui.Media.Brush? background, System.Drawing.Size client)
    {
        var box = new Size(client.Width, client.Height);

        return background switch
        {
            LinearGradientBrush linear => GradientPainter.CreateBrush(linear, box),
            RadialGradientBrush radial => GradientPainter.CreateBrush(radial, box),
            _ => null,
        };
    }

    /// <summary>
    /// 画描边。四边等宽时走 <c>DrawRectangle</c>（GDI+ 的快路径），
    /// 不等宽时四条边分别画 —— <b>四边等宽是绝对主流</b>（<c>BorderThickness = 2</c>），
    /// 值得为它留一条不建 <c>GraphicsPath</c> 的快路径。
    ///
    /// <para>
    /// <b>矩形要向内收缩半个笔画宽</b>：GDI+ 的 <c>Pen</c> 是<b>以给定坐标为中心</b>
    /// 向两侧各画线宽的一半。若直接按客户区边界画，最外圈的半个像素会落在控件外面被裁掉，
    /// 表现为"边框看起来比设定值细一半"。所以这里用 <c>width-1</c> 的矩形传进去，
    /// 让笔画正好落在边界内侧。
    /// </para>
    ///
    /// <para>
    /// <b>圆角用 <c>GraphicsPath</c> 的圆弧拼接</b>：GDI+ 没有"圆角矩形描边"的一步 API，
    /// 需要自己拼四段 <c>ArcTo</c> + 收口。半径先按"半宽半高"钳制，
    /// 否则当用户设了比控件还大的圆角时，四段圆弧会互相交叠画出异形。
    /// </para>
    /// </summary>
    void PaintBorder(Panel panel, PaintEventArgs e)
    {
        if (!NeedsBorderPaint()) return;
        if (_borderBrush is not SolidColorBrush solid) return;

        var client = panel.ClientSize;
        if (client.Width <= 0 || client.Height <= 0) return;

        var color = System.Drawing.Color.FromArgb(solid.Color.A, solid.Color.R, solid.Color.G, solid.Color.B);

        // Core 下发的线宽/圆角都是<b>逻辑</b>值，而下面画的每一个坐标都是
        // <b>物理</b>像素（client 就是 ClientSize）。换算必须在进入几何之前做完 ——
        // GDI+ 的 Pen 宽度不接受"逻辑单位"，漏了就是 150% 下边框只有设定值的 2/3 细。
        // 逐边换算不会破坏"四边等宽"这个判据：四个值乘同一个因子，相等关系保持不变。
        var thickness = Dpi.ToDevice(panel, _borderThickness);
        var radius = Dpi.ToDevice(panel, _cornerRadius);

        // 四边等宽 → 用最大值当统一线宽（不等宽的情况见下面的分支）。
        bool uniform = thickness.Left == thickness.Top
                    && thickness.Top == thickness.Right
                    && thickness.Right == thickness.Bottom;

        if (uniform && radius.IsZero)
        {
            double w = Math.Max(0d, thickness.Left);
            if (w <= 0d) return;

            using var pen = new System.Drawing.Pen(color, (float)w);
            // 笔画以中心线为准，向内收半个线宽，避免外缘被裁掉（见方法注释）。
            float half = (float)(w / 2d);
            float rw = client.Width - (float)w;
            float rh = client.Height - (float)w;
            if (rw < 0f || rh < 0f) return;
            e.Graphics.DrawRectangle(pen, half, half, rw, rh);
            return;
        }

        // 圆角 / 不等宽：拼一条闭合的 GraphicsPath，用同一支笔一次描出来。
        using var path = BuildBorderPath(client, thickness, radius, out var penWidth);
        if (path is null || penWidth <= 0f) return;
        using var pathPen = new System.Drawing.Pen(color, penWidth);
        e.Graphics.DrawPath(pathPen, path);
    }

    /// <summary>
    /// 按圆角半径拼出描边路径。返回 <c>null</c> 表示无有效线宽可画。
    ///
    /// <para>
    /// <b>线宽与半径都必须是物理像素</b>：本方法拼出的每个坐标都会直接进 GDI+，
    /// 所以换算由调用方（<see cref="PaintBorder"/>）统一做完后传进来 ——
    /// 这里再乘一次就会变成"缩放的平方"。
    /// </para>
    ///
    /// <para>
    /// 半径钳制到"半宽 / 半高"：CSS 与 WPF 都用这条规则
    ///（浏览器里 <c>border-radius: 999px</c> 也不会把盒子画成异形）。
    /// GDI+ 的 <c>ArcTo</c> 本身不钳，不收敛就会在四角画出交叠的弧。
    /// （<see cref="RoundedRect.BuildPath"/> 内部也会各自钳一次，两处规则一致。）
    /// </para>
    ///
    /// <para>
    /// 画笔宽度取四边最大值：GDI+ 的单条路径只能用<b>一支</b>笔，无法逐边设宽。
    /// 所以"四边不等宽 + 圆角"这个组合在本平台降级为等宽描边 ——
    /// 这是真实的平台能力边界，写在这里而不是假装支持。
    /// </para>
    /// </summary>
    static System.Drawing.Drawing2D.GraphicsPath? BuildBorderPath(
        System.Drawing.Size client, Thickness thickness, CornerRadius radius, out float penWidth)
    {
        penWidth = (float)Math.Max(
            Math.Max(thickness.Left, thickness.Top),
            Math.Max(thickness.Right, thickness.Bottom));
        if (penWidth <= 0f) return null;

        // 内缩半个线宽，与矩形快路径同一个理由。圆角几何在共用的 BuildRoundedRectPath 里。
        float half = penWidth / 2f;
        float w = client.Width - penWidth;
        float h = client.Height - penWidth;
        if (w < 0f || h < 0f) return null;

        return BuildRoundedRectPath(half, half, w, h, radius);
    }

    /// <summary>
    /// 拼一条圆角矩形路径（顺时针四段弧）。填充与描边共用 ——
    /// 描边侧先内缩半个笔画宽再调进来，填充侧原样传客户区，
    /// 两处的圆角几何（钳制规则、弧的拼法）因此永远一致。
    ///
    /// <para>
    /// 半径不能超过一半的宽/高，否则四角圆弧会交叠 —— 与描边路径同一条钳制规则。
    /// </para>
    /// </summary>
    static System.Drawing.Drawing2D.GraphicsPath BuildRoundedRectPath(
        float x, float y, float w, float h, CornerRadius cornerRadius)
        => RoundedRect.BuildPath(x, y, w, h, cornerRadius);

    void DetachPaint(Panel panel)
    {
        if (_paintHandler is null) return;
        panel.Paint -= _paintHandler;
        _paintHandler = null;
    }

    /// <summary>
    /// 容器的属性映射。
    ///
    /// <para>
    /// <see cref="IBorder"/> 的三个键注册在这里（而不是全局 <c>ViewMapper</c>）：
    /// 边框只对"容器"这一类视图有意义，而 <c>ViewMapper</c> 是八个平台所有 handler
    /// 共享的上游 —— 往那里加键会让窗口、按钮等全部无条件生效。
    /// 契约测试把 <c>ViewMapper</c> 的键空间锁成恰好 <c>{ Background }</c> 就是为了拦这个。
    /// </para>
    ///
    /// <para>
    /// <b>三个键都指向同一个处理函数</b>：平台侧画一根圆角边框需要同时知道
    /// 线宽、颜色、圆角，分开处理会让中间态可见（"先设了颜色但厚度还是上一次的"）。
    /// 详见 <see cref="IBorderSetter.SetBorder"/>。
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
    /// <para>
    /// <b>为什么从 <c>virtualView</c> 重新取值、而不是读 handler 上的字段</b>：
    /// 本函数被三个键各自触发，任意一个变化时都要拿到"这一刻"的三个值。
    /// 从视图上读是唯一能保证三者同源的来源。
    /// </para>
    ///
    /// <para>
    /// <b>非 <see cref="IBorder"/> 的容器直接跳过</b>：<c>Panel</c> / <c>StackPanel</c> /
    /// <c>Grid</c> / <c>Canvas</c> 都用本类型的 mapper，它们没有边框属性 ——
    /// 这不是错误，是可降级能力的正常路径（与 <c>MapBackground</c> 里
    /// "非 IView 就跳过"是同一种判断）。
    /// </para>
    /// </summary>
    static void MapBorder(IPanelHandler viewHandler, IPanel virtualView)
    {
        if (viewHandler is not IBorderSetter setter) return;
        if (virtualView is not IBorder border) return;

        // 负值按 0 处理 —— "画一根负宽的线"在 GDI+ 是未定义行为（见 IBorderSetter 的契约）。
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

    protected override PlatformView<Panel> CreatePlatformElement()
    {
        // 用 BufferedPanel 而不是裸 Panel：渐变要靠自绘（见 OnPanelPaint），
        // 而自绘要开双缓冲与"尺寸变化就重绘"，这两个开关都是 protected。
        var panel = new BufferedPanel();
        return new PlatformView<Panel>(panel, panel.Handle, panel.Dispose);
    }

    protected override void ConnectHandler(IPanel virtualView, PlatformView<Panel> platformView) 
    {
        if (platformView.View is BufferedPanel bp)
            bp.Owner = virtualView as IPointerTarget;
    }

    protected override void DisconnectHandler(IPanel virtualView, PlatformView<Panel> platformView)
    {
        if (platformView.View is BufferedPanel bp)
            bp.Owner = null;
        _cursor = null;
        // 先摘回调再清子控件：控件可能被复用，留着回调会让它继续按上一轮的画笔重绘。
        if (platformView.View is { } panel)
        {
            DetachPaint(panel);
            // 原生档的背景图是平台自己画的，摘回调管不到它 —— 必须显式撤下，
            // 否则复用到这个控件的下一个视图会白得一张图。
            panel.BackgroundImage = null;
        }

        // 解出来的位图由 Handler 持有，视图被回收前要放掉（一张 32bpp 图并不小）。
        _image.Dispose();
        _imageSelfDraw = false;

        _background = null;
        _borderBrush = null;
        _borderThickness = Thickness.Zero;
        _cornerRadius = CornerRadius.Zero;

        platformView.View?.Controls.Clear();
    }

    static void MapWidth(IPanelHandler viewHandler, IPanel virtualView)
    {
        var panel = viewHandler.PlatformView?.View;
        if (panel is null || virtualView is null) return;
        // Core 给的是逻辑像素，WinForms 收的是物理像素 —— 换算收在 Dpi 里。
        int w = Dpi.ToDevice(panel, virtualView.Width);
        if (panel.Width != w) panel.Width = w;
    }

    static void MapHeight(IPanelHandler viewHandler, IPanel virtualView)
    {
        var panel = viewHandler.PlatformView?.View;
        if (panel is null || virtualView is null) return;
        int h = Dpi.ToDevice(panel, virtualView.Height);
        if (panel.Height != h) panel.Height = h;
    }

    /// <summary>
    /// 挂载子视图，并落到 Core 指定的位置。
    ///
    /// <para>
    /// <b>z 序约定（2026-09-15 实测修正）</b>：Core 的顺序语义是
    /// <b>后面的画在上面</b>（<c>ViewChildrenCollection</c> 追加即置顶；
    /// WinUI <c>Canvas.Children</c> / Wasm DOM 都直接按同序插入，见各处 <c>MapAdd</c>）。
    /// 而 WinForms 的 <c>Controls</c> 恰好<b>相反</b> —— <c>Controls[0]</c> 在最上层
    /// （实测：先 <c>Add</c> 的两个重叠控件，<c>GetChildAtPoint</c> 命中的是先进集合的那个，
    /// 即索引 0 压住了索引 1；<c>BringToFront()</c> 会把该控件挪到索引 0）。
    /// </para>
    ///
    /// <para>
    /// 因此这里<b>必须把 Core 索引翻转</b>再落到集合上：
    /// <c>WinFormsIndex = Count - 1 - CoreIndex</c>。
    /// 直接写 <c>SetChildIndex(child, change.Index)</c> 会把层次整个倒过来 ——
    /// 表现为"Core 里最后加的（应在最上）反而被最先加的盖住"，
    /// 例如 Grid 同一格里先放了个铺满的大控件、后放个小控件，小控件会消失（实机踩到）。
    /// </para>
    ///
    /// <para>
    /// 做法是"先追加再 SetChildIndex"，而不是直接按索引插入：
    /// <c>Controls.Add</c> 会走完整的父子绑定流程（创建句柄、触发 OnParentChanged 等），
    /// 而 <c>SetChildIndex</c> 只动顺序，不重复做绑定。
    /// 两者配合既保证了绑定正确，又把顺序摆到位。详见 <see cref="LayoutCommands.Insert"/>。
    /// </para>
    /// </summary>
    static void MapAdd(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var panel = viewHandler.PlatformView?.View;
        if (panel is null) return;
        if (change.Child.Handler?.PlatformView?.View is not Control childControl) return;

        panel.Controls.Add(childControl);

        // index < 0 表示"追加到末尾"：此时 Add 已把控件放到最后一个索引，
        // 而"最后一个索引"在 WinForms 里正好是最底层 —— 这恰恰是 Core"最后加的在最上"的
        // 反面，所以追加分支也必须翻转（不能就此放过）。
        //
        // 翻转公式：WinForms 索引 0 = 最上层 = Core 的最后一个 → 目标索引 = Count - 1 - change.Index。
        // 翻转后的目标索引若不合规（批量操作期间 Core 与平台的 Count 可能短暂不一致），
        // 退回"按已追加的位置"而不是抛异常，与 WinUI/Wasm 的兜底策略一致。
        int count = panel.Controls.Count;
        int coreIndex = change.Index < 0 ? count - 1 : change.Index;
        int target = count - 1 - coreIndex;

        if (target >= 0 && target < count && panel.Controls.GetChildIndex(childControl) != target)
            panel.Controls.SetChildIndex(childControl, target);
    }

    static void MapRemove(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (change.Child.Handler?.PlatformView?.View is not Control childControl) return;
        var panel = viewHandler.PlatformView?.View;
        if (panel is null) return;

        panel.Controls.Remove(childControl);
    }

    static void MapClear(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        var panel = viewHandler.PlatformView?.View;
        if (panel is null) return;
        panel.Controls.Clear();
    }

    static void MapSetFrame(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not Rect rect) return;
        var panel = viewHandler.PlatformView?.View;
        if (panel is null) return;

        int x = Dpi.ToDevice(panel, rect.X);
        int y = Dpi.ToDevice(panel, rect.Y);
        int w = Dpi.ToDevice(panel, rect.Width);
        int h = Dpi.ToDevice(panel, rect.Height);
        if (panel.Location != new System.Drawing.Point(x, y)) panel.Location = new System.Drawing.Point(x, y);
        if (panel.Size != new System.Drawing.Size(w, h)) panel.Size = new System.Drawing.Size(w, h);
    }
}
