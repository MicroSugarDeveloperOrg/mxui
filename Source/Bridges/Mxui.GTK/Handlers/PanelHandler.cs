using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using IPanelHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPanel, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Layout>>;

namespace MicroSugar.Mxui.GTK;

/// <summary>One GTK container carries Core's Panel, StackPanel, and Grid frames.</summary>
public class PanelHandler : ViewHandler<IPanel, PlatformView<Layout>>, IPanelHandler, IBackgroundSetter, IBorderSetter, IClipBoundsSetter, ICursorSetter, IPointerLocker
{
    public PanelHandler() : base(PanelMapper, PanelCommandMapper) { }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 GTK3 落地：<b>两个方向都是无操作</b>
    /// —— 但本平台"无操作"的<b>理由与 WinForms 完全不同</b>，值得说清。
    ///
    /// <para>
    /// <b>GTK3 的裁剪本来是免费的、稳定的</b>：每个控件有一个 <c>clip</c> 字段，
    /// 由 GTK 自己维护 —— 只要容器没有在 <c>::size-allocate</c> 里调用
    /// <c>gtk_widget_set_clip</c>，<b>clip 就等于该控件自己的 allocation</b>。
    /// 探针实测：宿主 180x140、子控件 120x100 摆在 (120,100) 时，
    /// 子控件在自己 draw 里读到的 <c>cr.ClipExtents()</c> 是 <b>60x40</b>，
    /// 而且<b>两条重绘路径（整树重绘 / 只 QueueDraw 子控件）读数完全一致</b>。
    /// </para>
    ///
    /// <para>
    /// <b>那用户报的"点一个按钮另一个消失"是什么</b>：不是"GTK3 不支持裁剪"，
    /// 而是<b>我们违反了 GTK3 的 clip 契约</b>。<c>gtk_widget_set_clip</c> 的官方原文
    /// （3.14+）：<i>"The clip set should be the area that widget draws on.
    /// If widget is a GtkContainer, <b>the area must contain all children's clips</b>.
    /// If this function is not called by widget during a ::size-allocate handler,
    /// the clip will be set to widget's allocation."</i>
    /// 而 <see cref="Layout"/> 会把子控件的 allocation 摆到容器<b>之外</b>
    /// （Canvas 越界是框架设计内的常态 —— 见 <see cref="IView.ClipToBounds"/> 的第三层说明），
    /// 于是契约被破坏、绘制结果<b>未定义</b>：同一份几何在"完整 / 空白 / 裁掉"三种表现间摇摆。
    /// </para>
    ///
    /// <para>
    /// <b>所以本属性对 GTK3 的价值是"把语义从看不出来变成写明的"</b>：
    /// 声明 <c>ClipToBounds = true</c>（框架默认值）等于明确表态"越界就该被裁"，
    /// 与 WinForms / Wasm / Android 一侧对齐。本平台该做的是"<b>声明</b>"，
    /// 而不是去实现下面那条昂贵的 <c>false</c> 路径。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>但必须说清：本桥这次没有改动任何代码路径</b>（<c>true</c>/<c>false</c> 都是无操作），
    /// 所以<b>用户报的那个"点一个按钮另一个消失"是否消失，只能真机复跑才知道</b>。
    /// 两种可能都要准备好：
    /// <list type="number">
    /// <item><b>不再复现</b> —— 说明那三种表现确实属于"未定义行为"，
    /// 被契约收敛掉了（本次落地的主要收益即此）。</item>
    /// <item><b>仍然复现</b> —— 说明它在 GTK 的默认路径之外还能被触发。
    /// 那下一步要么继续挖上面第二条路（自研容器自带 <c>GdkWindow</c>），
    /// 要么反过来在 Core 侧限制越界摆放 —— 后者是产品级决定
    /// （等于放弃 Canvas 的绝对定位语义），<b>不能单方面做</b>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b><c>false</c>（让越界确定可见）为什么不做</b>：两条路都<b>实测死掉了</b>，
    /// 写在这里免得下次再走一遍：
    /// <list type="number">
    /// <item><b>按文档字面照抄 <c>SetClip(自己 ∪ 子元素)</c></b>：宿主自己的 clip 确实变成了
    /// 240x200，但<b>子控件零次 draw</b> —— 不但没得到"溢出可见"，反而落进"空白"那一态。
    /// （坐标约定与假设不符，实测它落在了窗口坐标系。）</item>
    /// <item><b>让自研容器自带 <c>GdkWindow</c></b>：必须自己重写 <c>OnRealize</c> 建窗口；
    /// 只设 <c>HasWindow = true</c> 会让 GTK 在 <c>gtk_widget_real_realize</c> 的断言
    /// <c>!has_window(widget)</c> 上失败并<b>abort 整个进程</b>。</item>
    /// </list>
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // 两个方向都无事可做：true 就是 GTK3 的默认行为（未声明 clip ⇒ clip = allocation），
        // false 没有已验证路径。详见上面那段注释 —— 那是本方法存在的**全部意义**
        //（把"GTK3 为什么不用写代码"这件事记在代码里，而不是留给人反复重新推导）。
        //
        // ⚠️ 除非真机复跑发现"越界时的三种表现"又回来了 —— 那说明 Layout 的
        // 越界摆法带来的未定义行为在别的路径上还能被触发，要回到上面那两条路继续挖。
    }

    // 最近一次下发的光标形状。
    CursorShape? _cursor;

    /// <summary>
    /// <see cref="IView.Cursor"/> 的 GTK3 落地：<c>Gdk.Cursor</c>。
    /// </summary>
    void ICursorSetter.SetCursor(CursorShape shape)
    {
        if (_cursor == shape) return;
        _cursor = shape;

        if (PlatformView?.View is { } widget)
        {
            var surface = Native.Abi.gtk_widget_get_window(widget.Handle);
            if (surface == IntPtr.Zero) return;
            var name = MapCursor(shape);
            Native.Gdk.WindowSurface.Cursor(surface, Native.Abi.gtk_widget_get_display(widget.Handle), name);
        }
    }

    static string MapCursor(CursorShape shape) => shape switch
    {
        CursorShape.Default => "default",
        CursorShape.Arrow => "default",
        CursorShape.IBeam => "text",
        CursorShape.Wait => "wait",
        CursorShape.Cross => "crosshair",
        CursorShape.SizeUpDown => "ns-resize",
        CursorShape.SizeLeftRight => "ew-resize",
        CursorShape.SizeNorthWestSouthEast => "nwse-resize",
        CursorShape.SizeNorthEastSouthWest => "nesw-resize",
        CursorShape.SizeAll => "move",
        CursorShape.No => "not-allowed",
        CursorShape.Hand => "pointer",
        CursorShape.Help => "help",
        CursorShape.UpArrow => "n-resize",
        CursorShape.None => "none",
        _ => "default",
    };

    // 指针锁定状态。LockPointer / UnlockPointer 之间缓存，IsPointerLocked 直接读它。
    bool _isPointerLocked;

    /// <summary>
    /// <see cref="IPointerLocker"/> 的 GTK3 落地。
    ///
    /// <para>
    /// <b>降级说明</b>：GtkSharp 3.24 的绑定里未导出 <c>Gdk.Pointer.Grab</c> /
    /// <c>Gdk.Seat.Grab</c>，所以本平台用"隐藏光标 + 跟踪状态"近似指针锁定 ——
    /// 与 WinForms 那条 <c>Cursor.Clip + Cursor.Hide</c> 是同一种降级立场：
    /// 能力接口如实声明、平台做不到的部分如实降级。
    /// <c>"none"</c> 是 GTK3 CSS cursor 名，在 X11/Wayland 上解析为透明光标。
    /// </para>
    /// </summary>
    void IPointerLocker.LockPointer()
    {
        if (PlatformView?.View is not { } widget) return;
        var window = Native.Abi.gtk_widget_get_window(widget.Handle);
        if (window == IntPtr.Zero) return;

        Native.Gdk.WindowSurface.Cursor(window, Native.Abi.gtk_widget_get_display(widget.Handle), "none");
        _isPointerLocked = true;
        PointerLockChanged?.Invoke(this, EventArgs.Empty);
    }

    void IPointerLocker.UnlockPointer()
    {
        if (PlatformView?.View is not { } widget) return;
        var window = Native.Abi.gtk_widget_get_window(widget.Handle);
        if (window != IntPtr.Zero)
        {
            // 恢复 ICursorSetter 最近一次下发的光标形状；没设过就交还默认。
            Native.Gdk.WindowSurface.Cursor(window, Native.Abi.gtk_widget_get_display(widget.Handle),
                _cursor is { } shape ? MapCursor(shape) : null);
        }
        _isPointerLocked = false;
        PointerLockChanged?.Invoke(this, EventArgs.Empty);
    }

    bool IPointerLocker.IsPointerLocked => _isPointerLocked;

    // —— 全局指针监控 ——
    // 本 Handler **不再**实现轮询（旧的 IPointerPoller 已退役）。
    // 读"指针此刻在屏幕哪儿、按着什么键"是操作系统级事实，与有没有视图无关，
    // 挂在视图 Handler 上等于"读全局事实要先找个视图借道"——
    // 现在它走应用级平台服务通道：Mxui.GTK/PointerMonitorProvider.cs，
    // 由宿主用 .UsePointerMonitor<PointerMonitorProvider>() 注册。
    //
    // ✅ 那份实现已于 2026-09-21 从 None 恢复为 Poll。
    //    2026-09-18 的取证没错 —— GtkSharp 的 pointer-position 绑定确实是坏的：
    //      路 A：Gdk.Device.GetPosition / GetPositionDouble → 会让 GTK 内部状态损坏，
    //            紧接的第一次 Gtk.Button.set_Label 直接 0xC0000005 崩；
    //      路 B：Gdk.Window.GetPointer / GetDevicePosition / AtPointer → 不崩，
    //            但第一个 out 参数全是垃圾（GtkSharp 3.24.24.95 的 Int32& marshalling 缺陷）。
    //    但那缺陷在**生成的绑定代码**里，不在 GDK 里 —— 换成框架自持 P/Invoke
    //    （Gtk3PointerInterop.cs）整条路就通了：全程只传裸指针 + out int，
    //    **从不还原托管 GObject**，恰好避开两条死路的共同根因。
    //
    //    ⚠️ 那份实现**不在本 Handler 里**，也**不要搬回来**：位置与按键都由 GDK 直接查
    //    （gdk_device_get_position / gdk_device_get_state），不需要任何窗口或视图参与。
    //    修饰键映射复用 GtkKeyMap.ToModifiers，与键盘通道共用一份，避免两条路径漂移。
    //    （旧注释曾建议修饰键走 Gdk.Keymap.Default.ModifierState —— 实测不必：
    //     gdk_device_get_state 一次调用同时给出修饰键与鼠标按钮位，已逐位对过 Win32。）
    //
    // 本 Handler 只负责"事件通道"：指针事件到达时喂 PointerStateService（视图本地坐标）。

    public event EventHandler? PointerLockChanged;

    /// <summary>
    /// 承载背景样式用的 CSS class 名。
    ///
    /// <para>
    /// <b>为什么用 class 而不是节点名</b>：GTK 的 CSS 选择器匹配的是"节点的 CSS 名"，
    /// 而自定义 widget 类不自己调 <c>gtk_widget_class_set_css_name</c> 时会<b>继承父类的名字</b>
    /// （GTK 文档原话；<c>Gtk.Widget</c> 的默认是 <c>widget</c>）。我们的宿主
    /// <see cref="Layout"/> 是 <c>Gtk.Container</c> 的子类，它<b>不是</b> <c>box</c> ——
    /// 早先写的 <c>box { ... }</c> 对它是<b>静默不命中</b>的（不命中既无效果也不报错，所以特别难查）。
    /// CSS class 与节点名无关，加在控件自己身上就一定匹配得上。
    /// </para>
    ///
    /// <para>
    /// 另一条路是给 <see cref="Layout"/> 调 <c>SetCssName(gtype, "...")</c> 直接改类名
    /// （Gtk# 把它暴露成 protected static，内部就是 <c>gtk_widget_class_set_css_name</c>），
    /// 但那要拿到自己的 GType 且理应在类初始化阶段做；用 class 更直接、也不碰类级状态。
    /// </para>
    /// </summary>
    internal const string BackgroundCssClass = "brush-host";

    // 与 WindowHandler 同样的问题：gtk_style_context_add_provider 只做「插入」不做「替换」，
    // 每次重新映射都新挂一个 provider 会让 cascade 单调增长、旧样式一直留在表里。
    // 所以由 Handler 持有当前 provider，重挂前先 RemoveProvider 再 Dispose。
    Native.CssProvider? _backgroundProvider;

    // 最近一次下发的填充。留着它是因为渐变需要尺寸才能生成 CSS ——
    // 属性变更与布局完成是两个时刻，属性先到、尺寸后到，所以必须能"等尺寸来了再算一次"。
    Brush? _background;

    // 最近一次下发的边框。与 _background 同一个理由：背景与边框会生成<b>同一段</b> CSS，
    // 任意一个变化都要拿"这一刻"的另一个值一起重算（见 BuildHostCss）。
    Thickness _borderThickness = Thickness.Zero;
    Brush? _borderBrush;
    CornerRadius _cornerRadius = CornerRadius.Zero;

    // 最近一次 SetFrame 给出的自身尺寸。零值 = 还没布局。
    Size _boxSize;

    // 已应用的那段 CSS。SetFrame 每次尺寸变化都会走到重算逻辑，
    // 而重挂 provider 需要重新解析一遍 CSS —— 内容没变就整段跳过。
    string? _appliedCss;

    /// <summary>
    /// <see cref="IView.Background"/> 的 GTK3 落地：生成一段 CSS 应用到这个容器上。
    ///
    /// GTK3 里"给容器设底色"没有直接的属性（不像 WinUI 有 <c>Panel.Background</c>），
    /// 标准做法就是 CSS。CSS 的填充能力比原生属性强得多，所以这里是本框架里
    /// <b>Brush 支持得最完整</b>的一条路。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>background-color</c>。</item>
    /// <item><see cref="LinearGradientBrush"/> —— <c>background-image: linear-gradient(...)</c>
    /// （CSS 里渐变属于"图像"，不是"颜色"）。需要 GTK 3.20+ 的标准 CSS 渐变语法。</item>
    /// <item><see cref="RadialGradientBrush"/> —— <c>background-image: radial-gradient(...)</c>，
    /// 椭圆半径与焦点都是原生语法，是本框架里唯一能完整表达径向渐变的平台。</item>
    /// <item><see cref="ImageBrush"/> —— <c>background-image: url("file:///…")</c>
    /// 加 <c>background-size</c> / <c>-position</c> / <c>-repeat</c> 三条附属属性。
    /// <b>但只支持 <see cref="ImageSource.Path"/> 来源</b>：<c>Bytes</c> / <c>Stream</c>
    /// 需要 <c>data:</c> URI，而 GTK3 的解析器<b>接受它却渲染零像素</b>（已实测），
    /// 内存态贴图在本平台没有通路。</item>
    /// <item>其余形态 —— <b>降级为不干预</b>，
    /// 撤下之前的 provider，交还主题默认外观。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 这个容器背景在 2026-09 之前一直是"静默失效"的</b>（Chister 实机发现：渐变与纯色
    /// 都看不到）。两个原因叠加，缺修一个都还是没效果：
    /// <list type="number">
    /// <item><b>选择器没命中</b> —— 早先写的是 <c>box { ... }</c>。GTK 的选择器匹配的是节点的
    /// CSS 名，而自定义 widget 类不调 <c>set_css_name</c> 就<b>继承父类的名字</b>；<see cref="Layout"/>
    /// 是 <c>Gtk.Container</c> 的子类，名字不是 <c>box</c>（<c>box</c> 是 <c>Gtk.Box</c> 的名字 ——
    /// GTK4 那边宿主恰好就是原生 <c>Gtk.Box</c>，所以只有 GTK3 出问题）。
    /// 选择器不命中既不生效、也不报错。修法见 <see cref="BackgroundCssClass"/>。</item>
    /// <item><b>没人画</b> —— GTK3 的 CSS 背景由控件自己在 draw vfunc 里画
    /// （<c>GtkBox</c>/<c>GtkButton</c> 都显式调 <c>gtk_render_background()</c>），
    /// 而 <c>GtkContainer</c> 不替子类画。修法见 <c>Layout.OnDrawn</c>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>渐变为什么在这里还要挂 SetFrame</b>：CSS 的 <c>linear-gradient</c> 收的是"角度 + 沿途比例"，
    /// 而角度取决于盒子的宽高比 —— 同一个 <c>(0,0) → (1,1)</c> 在方盒与扁盒上是两个角度。
    /// 所以尺寸一变就得重算一次（见 <see cref="MapSetFrame"/>）。
    /// 收进来的角度由 <see cref="LinearGradientProjection"/> 统一算好，
    /// 这里只负责拼字符串 —— 几何不在 Bridge 里重复实现一遍。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        _background = brush;
        ApplyBackgroundCss();
    }

    /// <summary>
    /// <see cref="IBorder"/> 的 GTK3 落地：与背景<b>合并生成同一段 CSS</b>。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>（CSS 的 <c>border</c> 能力很完整）：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> / <see cref="LinearGradientBrush"/> ——
    /// <b>都能画</b>。纯色走 <c>border-color</c>；渐变走 <c>border-image</c>
    /// （见 <see cref="BuildHostCss"/> 的说明）。</item>
    /// <item><see cref="RadialGradientBrush"/> —— <b>降级不画</b>（2026-09 现状）。
    /// CSS 的 <c>border-image</c> 本身能收 <c>radial-gradient</c>，技术上只差一行；
    /// 但渐变边框的 slice 语义与径向渐变"视觉上是一整个椭圆"的性质冲突明显 ——
    /// 切成九宫格后每一边拿到的是椭圆的一个碎片，画出来不像"径向渐变的边框"。
    /// 在把八平台的渐变边框行为对齐之前，先保持与其它平台同样的"不画"。
    /// <para>
    /// <b>这不是推测，是实测结论</b>（2026-09-15，GTK 4.24 真实 CSS 解析器 +
    /// 离屏渲染 + 像素回读，两者几何与 slice 语义同源）：
    /// <list type="bullet">
    /// <item>解析：<c>border-image: radial-gradient(…) 12 / 12px</c> <b>能通过</b>，
    /// 不抛 <c>GLib.GException</c> —— 所以这条限制不是"GTK 不认"，而是"画出来不对"。</item>
    /// <item>像素：把边框带（外圈 12px）的像素投影回渐变进度 <c>t∈[0,1]</c>，
    /// 径向方案只覆盖 <c>t = 0.841..1.000</c>（<b>跨度 0.159</b>），
    /// 其中 <b>81.1%</b> 的像素挤在终点色附近、<b>0.0%</b> 能摸到起点色；
    /// 而同样写法的线性渐变边框跨度是 <c>0.004..0.996</c>（<b>0.992</b>）。
    /// 即：径向渐变被 slice 压成一整圈纯色，渐变的视觉身份完全丢失。</item>
    /// <item>替代方案（不用 <c>border-image</c>，改成整盒铺径向渐变 + 中心透明洞做"环"）
    /// 同样不成立：不透明部分只覆盖渐变的一段（实测跨度 0.475~0.832 且可控性差，
    /// 洞的边界会把渐变截断），并不能还原"完整的径向渐变边框"。</item>
    /// </list>
    /// 结论：本平台<b>没有</b>能正确表达径向渐变描边的渲染路径。
    /// 待八平台一起讨论"径向描边"该是什么语义（或是干脆明确不支持）后再动。
    /// </para></item>
    /// <item><see cref="ImageBrush"/> —— <b>降级不画</b>。
    /// CSS 与原生九条路里都不存在"贴图沿边框走一圈"的语义
    ///（<c>border-image</c> 会把图切成九块碎片，与径向渐变描边是同一类问题），
    /// 所以与其余平台统一"不做"。</item>
    /// <item>圆角 —— <c>border-radius</c>，四角可不同。</item>
    /// <item>四边不同宽 —— <c>border-width: top right bottom left</c>，原生支持。</item>
    /// </list>
    /// 这是八个平台里边框能力最完整的一条路（与它背景能力最完整同理）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不单独挂一个 provider</b>：背景与边框生成的是同一个选择器
    /// （<c>.brush-host</c>）上的样式，分成两个 provider 会让 CSS 的层叠规则
    /// 决定谁赢 —— 而两个 <c>Application</c> 优先级的 provider 谁后挂谁赢，
    /// 于是"改了边框颜色导致背景丢了"这种问题会出现。合并成一段就没有层叠可言：
    /// 每次都是这一段的最终值。见 <see cref="BuildHostCss"/>。
    /// </para>
    /// </summary>
    void IBorderSetter.SetBorder(Thickness thickness, Brush? brush, CornerRadius cornerRadius)
    {
        _borderThickness = thickness;
        _borderBrush = brush;
        _cornerRadius = cornerRadius;
        ApplyBackgroundCss();
    }

    /// <summary>
    /// 按当前填充 / 边框 / 自身尺寸重新生成容器 CSS 并应用。
    /// 内容与上次相同时整段跳过 —— 否则每次 SetFrame 都会重挂一遍 provider。
    ///
    /// <para>
    /// 方法名保留 <c>Background</c> 是历史原因（它先只做背景）；现在它负责
    /// "这个容器的整段外观 CSS"，边框是后加进来的。
    /// </para>
    /// </summary>
    void ApplyBackgroundCss()
    {
        if (PlatformView?.View is not { } layout) return;

        var css = BuildHostCss(_background, _borderThickness, _borderBrush, _cornerRadius, _boxSize);
        if (css == _appliedCss) return;
        _appliedCss = css;

        var style = Native.StyleContext.Get(layout.Handle);

        // 让选择器有东西可匹配：class 加在控件自己身上，与节点名无关。
        // 先用 HasClass 探一下 —— 重复连接时不会把同一个 class 累积成一长串。
        if (!style.HasClass(BackgroundCssClass)) style.AddClass(BackgroundCssClass);

        // 先撤下上一次的 provider。css 为 null 时就到此为止 = 不干预。
        if (_backgroundProvider is not null)
        {
            _backgroundProvider.Dispose();
            _backgroundProvider = null;
        }

        // 外观的绘制职责在容器自己身上（见 Layout.OnDrawn）：没有要画的填充与边框
        // 就明确关掉，免得它去渲染主题给这个节点留的默认外观。
        layout.PaintsAppearance = css is not null;

        if (css is null)
        {
            Native.Abi.gtk_widget_queue_draw(layout.Handle);
            return;
        }

        var provider = new Native.CssProvider();
        provider.LoadFromData(css);
        style.AddProvider(provider, StyleProviderPriority.Application);
        _backgroundProvider = provider;

        // AddProvider 会 invalidate 样式并触发重绘，但那一步未必同步落到本帧上；
        // 而"背景变了、尺寸没变"正是最容易漏掉重绘的场景。显式排一次更稳。
        Native.Abi.gtk_widget_queue_draw(layout.Handle);
    }

    /// <summary>
    /// 把填充与边框翻译成一段 GTK3 CSS；返回 <c>null</c> 表示"不干预"
    /// （背景与边框都不需要画）。
    ///
    /// <para>
    /// <b>填充部分</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> → <c>background-color</c>。</item>
    /// <item><see cref="LinearGradientBrush"/> → <c>background-image</c>，
    /// 同时把底色清成 transparent（否则主题底色会透过带 alpha 的色标显出来，
    /// 表现为"渐变的淡出部分发灰"这种很难查的偏差）。</item>
    /// <item><see cref="RadialGradientBrush"/> → 同样走 <c>background-image</c>，
    /// 用 <c>radial-gradient(ellipse Rx% Ry% at Cx% Cy%, …)</c>。
    /// 相对坐标是 CSS 的原生模型，所以这条路径<b>不需要盒子尺寸</b>，
    /// 也不会因"背景先于布局设置"而算错。</item>
    /// <item><see cref="ImageBrush"/> → <c>background-image: url(…)</c> 加三条附属属性，
    /// 整段文本由共享的 <see cref="CssImageText"/> 给出（因此与 GTK4 逐字一致）。
    /// 与径向渐变同理<b>不需要盒子尺寸</b> —— <c>cover</c> / <c>contain</c> 的缩放
    /// 由 GTK 自己按实际分配尺寸算，不经过我们。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>边框部分是 2026-09-15 新增</b>，几条落地选择：
    /// <list type="bullet">
    /// <item><b>纯色边框</b>走 <c>border-width</c> + <c>border-style: solid</c> +
    /// <c>border-color</c>。这是最普通的路径。</item>
    /// <item><b>渐变边框</b>必须走 <c>border-image</c>：CSS 的 <c>border-color</c>
    /// 只收颜色，收不了渐变。<c>border-image</c> 的 <c>slice</c> 值取边框宽度，
    /// 表示"从图像边缘往里切这么厚的一圈当边框"。
    /// <b>注意 <c>border-image</c> 会覆盖 <c>border-radius</c></b>
    /// （CSS 规范：两者不能同时生效），所以渐变 + 圆角时圆角失效 ——
    /// 这是 CSS 的固有限制，不是本平台的疏漏，写在这里以免日后当成 bug 查。</item>
    /// <item><b>四边不同宽</b>用 CSS 的四值语法 <c>border-width: t r b l</c>
    ///（注意 CSS 的顺时针顺序是 上右下左，与 <see cref="Thickness"/> 的
    /// Left/Top/Right/Bottom 字段顺序不同 —— 必须按位置摆对，这处最容易写错）。</item>
    /// <item><b>圆角</b>用 <c>border-radius</c>，四值语法同样是
    /// 左上 右上 右下 左下 —— 与 <see cref="CornerRadius"/> 的顺序一致，可直搬。</item>
    /// <item><b>不写 <c>box-sizing</c>（2026-09-15 修，实机踩到）</b>：
    /// 这里曾经照 Web 的直觉写了 <c>box-sizing: border-box</c>，结果 GTK 直接抛
    /// <c>GLib.GException: 'box-sizing' is not a valid property name</c> ——
    /// <b>GTK 的 CSS 不是浏览器 CSS</b>，它只实现了一个子集，
    /// <c>box-sizing</c> 根本不在其中（GTK3 文档的 Box properties 一节只有
    /// <c>min-width</c> / <c>min-height</c> / <c>margin-*</c> / <c>padding-*</c>，
    /// 连 <c>width</c> / <c>height</c> 都没有）。
    /// 而且它在这里本来也<b>不需要</b>：GTK 控件的尺寸由容器的 allocation 决定，
    /// CSS 的边框画在控件自己的区域<b>之内</b>，不存在 Web 那种"content-box 让边框往外长、
    /// 把盒子撑大"的模型 —— 所以 GTK 天然就是 border-box 语义，与 Core 把边框算进外框
    /// （见 <c>Border.ContentInset</c>）的算法吻合。写它是多余且致命的。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>GTK CSS 的容错是"整条规则作废 + 抛异常"，不是"忽略这一条"</b>：
    /// 上面那个异常不是警告 —— 它会从 <c>LoadFromData</c> 里抛出来，
    /// 把整段背景/边框样式一起废掉。所以<b>往 GTK CSS 里加任何属性前，
    /// 先去 GTK3 的 "CSS Properties" 文档确认它在受支持列表里</b>，
    /// 不要凭 Web CSS 的经验写。
    /// </para>
    ///
    /// <para>
    /// <b>为什么底色透明在"只有边框"时也要写</b>：本框架的 <c>null</c> 背景语义是
    /// "不干预"，此时不该由我们写 <c>background-color</c> —— 让主题接管。
    /// 只有真的要画渐变时才明确清透明。这与原实现的分支保持一致。
    /// </para>
    /// </summary>
    internal static string? BuildHostCss(
        Brush? background, Thickness borderThickness, Brush? borderBrush, CornerRadius cornerRadius, Size box)
    {
        // —— 填充 ——
        string? backgroundCss = background switch
        {
            SolidColorBrush solid =>
                FormattableString.Invariant(
                    $"background-color: {CssGradientText.ToCssColor(solid.Color)};"),

            // 渐变在 CSS 里是 background-image，不是 background-color。
            LinearGradientBrush gradient =>
                FormattableString.Invariant(
                    $"background-color: transparent; background-image: {CssGradientText.ToCssGradient(gradient, box)};"),

            // 径向渐变同样是 background-image。CSS 是唯一能完整表达它的后端：
            // 椭圆半径与焦点位置都有原生语法，所以这段不需要 box（相对坐标直搬）。
            RadialGradientBrush radial =>
                FormattableString.Invariant(
                    $"background-color: transparent; background-image: {CssGradientText.ToCssRadialGradient(radial, box)};"),

            // 贴图：background-image + 三条附属属性（size / position / repeat）。
            // 整段文本由共享的 CssImageText 给出，与 GTK4 侧<b>逐字一致</b> ——
            // 这是两个桥的硬约定（渲染结果一致是第一优先，所以不各拼一套）。
            //
            // 返回 null 的情形 = 连 URL 都拼不出来（既没有路径、字节也读不出来，或临时目录不可写）。
            //
            // 内存态来源（Bytes / Stream）走"落临时文件 → 同一条 file:/// 换算"，而不是 data: URI：
            // 本平台的解析器<b>接受</b> data: 却渲染零像素（两轮实测），那条路根本不存在；
            // 而 GTK4 本来能吃 data:（阶段四实测 20000 像素）—— 若两版各走一条，
            // 同一个 Brush 在两个 GTK 版本上的可绘制范围就不同了。统一落文件 → 两侧声明串仍逐字一致。
            // ⚠️ 那个临时文件<b>不要</b>在这里删：实测"首帧之前删掉 = 静默不画"，寿命由 ImageBytes 负责。
            ImageBrush image => CssImageText.ToGtkBackground(image),

            // null（不干预）与认不出的形态：不写填充相关的属性。
            _ => null,
        };

        // —— 边框 ——
        string? borderCss = null;
        bool draws = borderBrush is not null && HasAnyThickness(borderThickness);
        if (draws)
        {
            // 四值顺序是 CSS 的"上右下左"，与 Thickness 的字段顺序不同，按位置摆。
            // 写在单个插值串里（不能拆成两个 $"" 相加 —— FormattableString 要求整体一个字面量）。
            string width = FormattableString.Invariant(
                $"{borderThickness.Top:0.###}px {borderThickness.Right:0.###}px {borderThickness.Bottom:0.###}px {borderThickness.Left:0.###}px");

            if (borderBrush.TryGetSolid(out var color))
            {
                // 纯色：标准 border 三件套。border-style 必须显式给 solid ——
                // CSS 的默认 border-style 是 none，只设宽度和颜色的话什么都不会画。
                borderCss = FormattableString.Invariant(
                    $"border-style: solid; border-width: {width}; border-color: {CssGradientText.ToCssColor(color)};");
            }
            else if (borderBrush is LinearGradientBrush gradient)
            {
                // 渐变：border-image。slice 取边框厚度表示"切这么厚一圈当边框"。
                // 简写形式 slice 只收单个值，四边不等宽时取最大值（近似；
                // 渐变描边本身在 CSS 里就不支持逐边不同的宽度）。
                double slice = Math.Max(
                    Math.Max(borderThickness.Top, borderThickness.Right),
                    Math.Max(borderThickness.Bottom, borderThickness.Left));
                borderCss = FormattableString.Invariant(
                    $"border-style: solid; border-width: {width}; border-image: {CssGradientText.ToCssGradient(gradient, box)} {slice:0.###} / {slice:0.###}px;");
            }
            // 其余形态（径向渐变、贴图）：不画边框，降级。
            // 径向渐变的取舍理由见上方 SetBorder 的文档（2026-09-15 已实测取证）。
        }

        // 圆角只要"有边框或有背景"就值得写（圆角也作用于背景）。
        //
        // 这里**不再写 box-sizing**（2026-09-15 修，实机抛 GLib.GException 后拿掉）：
        // GTK 的 CSS 解析器不认这个属性名，而它的容错是"抛异常 + 整段样式作废"，
        // 不是 Web 那种"忽略未知属性"。详细理由见方法上方的 <para>。
        string? shapeCss = null;
        if (backgroundCss is not null || borderCss is not null)
        {
            // 四值顺序是 左上 右上 右下 左下 —— 与 CornerRadius 的字段顺序恰好一致，可直搬。
            string radius = FormattableString.Invariant(
                $"{cornerRadius.TopLeft:0.###}px {cornerRadius.TopRight:0.###}px {cornerRadius.BottomRight:0.###}px {cornerRadius.BottomLeft:0.###}px");

            shapeCss = $"border-radius: {radius};";
        }

        if (backgroundCss is null && borderCss is null) return null;

        return $".{BackgroundCssClass} {{ {backgroundCss}{borderCss}{shapeCss} }}";
    }

    /// <summary>
    /// 四边是否至少有一边非零。全零时不画（零宽的线画不出来）。
    ///
    /// <para>
    /// 负值也当作"不画"（<c>&gt; 0</c> 而非 <c>!= 0</c>）：
    /// CSS 不接受负的 border-width，透传过去会被整条规则丢弃，
    /// 连带把 <c>border-radius</c> 也一起丢掉 —— 净效果是"设了负边框导致圆角消失"。
    /// 在入口收敛成"不画"更可控。
    /// </para>
    /// </summary>
    static bool HasAnyThickness(Thickness t) =>
        t.Left > 0d || t.Top > 0d || t.Right > 0d || t.Bottom > 0d;

    public static IPropertyMapper<IPanel, IPanelHandler> PanelMapper = new PropertyMapper<IPanel, IPanelHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IView.Width)] = MapSize,
        [nameof(IView.Height)] = MapSize,
        [nameof(IBorder.BorderThickness)] = MapBorder,
        [nameof(IBorder.BorderBrush)] = MapBorder,
        [nameof(IBorder.CornerRadius)] = MapBorder,
    };

    /// <summary>
    /// 把当前三个边框值一次性转交给平台侧。
    ///
    /// <para>
    /// <b>从 <c>virtualView</c> 重新取值</b>而不是读 handler 字段：本函数被三个键各自触发，
    /// 任意一个变化时都要拿到"这一刻"的三个值，从视图读是唯一的同源来源。
    /// 非 <see cref="IBorder"/> 的容器（Panel / StackPanel / Grid / Canvas）直接跳过 ——
    /// 可降级能力的正常路径。
    /// </para>
    /// </summary>
    static void MapBorder(IPanelHandler handler, IPanel view)
    {
        if (handler is not IBorderSetter setter) return;
        if (view is not IBorder border) return;
        setter.SetBorder(
            Clamp(border.BorderThickness), border.BorderBrush, Clamp(border.CornerRadius));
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

    protected override PlatformView<Layout> CreatePlatformElement()
    {
        var host = new Layout();
        return new PlatformView<Layout>(host, host.Handle, host.Dispose);
    }

    protected override void ConnectHandler(IPanel virtualView, PlatformView<Layout> platformView)
    {
        if (platformView.View is { } host)
        {
            host.VirtualView = virtualView;
            host.GestureOwner = virtualView as IGestureTarget;

            Native.Abi.gtk_widget_add_events(host.Handle, (int)(Native.Gdk.EventMask.ButtonPressMask
                | Native.Gdk.EventMask.ButtonReleaseMask
                | Native.Gdk.EventMask.PointerMotionMask
                | Native.Gdk.EventMask.ScrollMask
                | Native.Gdk.EventMask.SmoothScrollMask
                | Native.Gdk.EventMask.EnterNotifyMask
                | Native.Gdk.EventMask.LeaveNotifyMask));

            if (virtualView is IPointerTarget pv)
            {
                _pointerView = pv;
                Native.GtkThread.Initialize();
                _pointerSignals = new Native.Gdk.EventSignal[]
                {
                    new(host.Handle, "button-press-event", OnButtonPress),
                    new(host.Handle, "button-release-event", OnButtonRelease),
                    new(host.Handle, "motion-notify-event", OnMotion),
                    new(host.Handle, "scroll-event", OnScroll),
                    new(host.Handle, "enter-notify-event", OnEnter),
                    new(host.Handle, "leave-notify-event", OnLeave)
                };
            }
        }
    }

    IPointerTarget? _pointerView;

    Native.Gdk.EventSignal[]? _pointerSignals;

    bool OnButtonPress(IntPtr handle)
    {
        if (_pointerView is null) return false;
        var ev = new Native.Gdk.PointerEvent(handle);
        var a = new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse)
        {
            X = ev.X, Y = ev.Y,
            Button = MapButton(ev.Button),
            Timestamp = ev.Time,
        };
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(a);
        _pointerView.OnPointerPressed(a);
        return false;
    }

    bool OnButtonRelease(IntPtr handle)
    {
        if (_pointerView is null) return false;
        var ev = new Native.Gdk.PointerEvent(handle);
        var a = new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse)
        {
            X = ev.X, Y = ev.Y,
            Button = MapButton(ev.Button),
            Timestamp = ev.Time,
        };
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(a);
        _pointerView.OnPointerReleased(a);
        return false;
    }

    bool OnMotion(IntPtr handle)
    {
        if (_pointerView is null) return false;
        var ev = new Native.Gdk.PointerEvent(handle);
        var a = new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse)
        {
            X = ev.X, Y = ev.Y,
            Timestamp = ev.Time,
        };
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(a);
        _pointerView.OnPointerMoved(a);
        return false;
    }

    bool OnScroll(IntPtr handle)
    {
        if (_pointerView is null) return false;
        var ev = new Native.Gdk.PointerEvent(handle);
        var scroll = new Native.Gdk.EventScroll(handle);
        var delta = GtkScrollInput.GetDelta(scroll);
        var a = new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse)
        {
            X = ev.X / Dpi.FactorOf(GetHost(this)!), Y = ev.Y / Dpi.FactorOf(GetHost(this)!),
            DeltaX = delta.X, DeltaY = delta.Y, IsPreciseWheel = scroll.IsTouchpad,
            Timestamp = ev.Time,
        };
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(a);
        _pointerView.OnPointerWheelChanged(a);
        return a.Handled;
    }

    bool OnEnter(IntPtr handle)
    {
        var a = new PointerEventArgs(PointerPhase.Entered, PointerDeviceType.Mouse);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(a);
        _pointerView?.OnPointerEntered(a);
        return false;
    }

    bool OnLeave(IntPtr handle)
    {
        var a = new PointerEventArgs(PointerPhase.Exited, PointerDeviceType.Mouse);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(a);
        _pointerView?.OnPointerExited(a);
        return false;
    }

    static MouseButton MapButton(uint button) => button switch
    {
        1 => MouseButton.Left,
        2 => MouseButton.Middle,
        3 => MouseButton.Right,
        _ => MouseButton.None,
    };

    protected override void DisconnectHandler(IPanel virtualView, PlatformView<Layout> platformView)
    {
        // 先撤下背景样式：provider 挂在平台控件的 StyleContext 上，
        // 控件 Dispose 前不摘掉会留下悬挂引用。
        // 缓存也要一并作废 —— 否则下次连接时内容相同会被当成"已应用"而跳过。
        // 边框状态一并清掉：handler 可能被复用，留着会让下一轮带着上一轮的框。
        _appliedCss = null;
        _background = null;
        _borderBrush = null;
        _borderThickness = Thickness.Zero;
        _cornerRadius = CornerRadius.Zero;

        if (platformView.View is { } widget)
        {
            // 先撤销"我要画外观"的申明：否则控件被复用时，会继续按上一轮留下的样式渲染背景与边框。
            widget.PaintsAppearance = false;

            if (_backgroundProvider is not null)
            {
                _backgroundProvider.Dispose();
                _backgroundProvider = null;
            }
        }

        if (platformView.View is not { } host) return;
        host.VirtualView = null;
        host.GestureOwner = null;
        _isPointerLocked = false;
        if (_pointerSignals is { } signals)
            foreach (var signal in signals) signal.Disconnect(host.LiveHandle);
        _pointerSignals = null;
        _pointerView = null;
        _cursor = null;
        if (host.LiveHandle != IntPtr.Zero) Native.Gtk.ContainerChildren.RemoveExcept(host.Handle);
    }

    static Layout? GetHost(IPanelHandler? handler) => handler?.PlatformView?.View;

    static void MapSize(IPanelHandler handler, IPanel view) { if (GetHost(handler) is { } host) Native.Abi.gtk_widget_queue_resize(host.Handle); }

    static void MapAdd(IPanelHandler handler, IPanel view, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var host = GetHost(handler);
        if (host is null || change.Child.Handler?.PlatformView?.View is not Widget child) return;
        Native.Abi.gtk_container_add(host.Handle, child.Handle);
        if (change.Index >= 0) host.MoveChildTo(child, change.Index);

        // ⚠️ 子视图的首个 SetFrame 可能先于这步 Add 到达（挂载晚于排布）——那一刻宿主还
        // 接纳不了它，帧被静默丢弃；此后 Core 的三道早退闸门看到"槽位没变"就永不重发，
        // 子树整体不可见。清掉子视图自己的 arrange 有效性，强制下一趟重排把帧重发一次
        // —— 与 Android / GTK4 桥的同一修法（GTK4 侧有实测取证注释）。
        if (change.Child is IView invalidatable) invalidatable.InvalidateArrange();
    }

    static void MapRemove(IPanelHandler handler, IPanel view, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var host = GetHost(handler);
        if (host is null || change.Child.Handler?.PlatformView?.View is not Widget child) return;
        Native.Abi.gtk_container_remove(host.Handle, child.Handle);
    }

    static void MapClear(IPanelHandler handler, IPanel view, object? args)
    {
        var host = GetHost(handler);
        if (host is null) return;
        Native.Gtk.ContainerChildren.RemoveExcept(host.Handle);
    }

    static void MapSetFrame(IPanelHandler handler, IPanel view, object? args)
    {
        if (args is not Rect frame) return;
        var host = GetHost(handler);
        if (host is null) return;

        // 记录自身尺寸并让背景重算一次。渐变的"角度"取决于盒子的宽高比
        // （同一个 (0,0)→(1,1) 在方盒和扁盒上是两个角度），而 Core 只在槽位真的
        // 变了的时候才发 SetFrame（见 View.Arrange 的短路），所以这里不会变成热路径。
        // 纯色与"尺寸未变"的情况都会被 ApplyBackgroundCss 里的缓存整段跳过。
        if (handler is PanelHandler panel)
        {
            panel._boxSize = new Size(frame.Width, frame.Height);
            panel.ApplyBackgroundCss();
        }

        // 容器在 Core 里同样也是"别人的子视图"，所以它自己也要被摆到父容器给的位置上。
        // 与 ButtonHandler 走同一条路：**不做父容器类型判断**，只问父能不能接纳一个帧。
        // 详见 IGtkFrameHost 的注释（为什么不能像 WinForms 那样把位置写在自己身上）。
        GtkFrameHosts.From(GtkPeers.Parent(host))?.SetChildFrame(host, frame);
    }
}

