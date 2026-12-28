using Gtk;
using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using IPanelHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPanel, MicroSugar.Mxui.PlatformView<Gtk.Box>>;

namespace MicroSugar.Mxui.GTK4;

/// <summary>GTK4 host for Core Panel, Stack, and Grid layout.</summary>
public class PanelHandler : ViewHandler<IPanel, PlatformView<Box>>, IPanelHandler, IBackgroundSetter, IBorderSetter, IClipBoundsSetter, ICursorSetter
{
    public PanelHandler() : base(PanelMapper, PanelCommandMapper) { }

    /// <summary>
    /// 最近一次下发的 <see cref="IView.ClipToBounds"/>。初值 <c>null</c> = "还没应用过"。
    ///
    /// <para>
    /// <b>这里可空是必需的</b>：GTK4 的原生默认是 <see cref="Overflow.Visible"/>（<b>不裁</b>），
    /// 与框架默认值（<c>true</c>，要裁）相反 ⇒ 装配时那次 <c>SetClipToBounds(true)</c>
    /// <b>必须真的写下去</b>。字段初值若写成 <c>true</c>，那次写入会被"值没变"的优化吃掉，
    /// 裁剪永远打不开。（GTK3 那边反而不用写代码 —— 它的默认就是裁。**同门两个桥方向相反**，
    /// 这正是"八平台矩阵"必须逐平台实测而不能照抄的原因。）
    /// </para>
    /// </summary>
    bool? _clipToBounds;

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 GTK4 落地：<c>Gtk.Widget</c> 的 <c>overflow</c>。
    ///
    /// <para>
    /// <b>本平台双向都支持</b>：<see cref="Overflow.Hidden"/> / <see cref="Overflow.Visible"/>。
    /// 官方 enum 原文（since 4.0）：<i>"Content is clipped to the bounds of the area.
    /// Content outside the area is not drawn and cannot be interacted with."</i>
    /// —— 注意它连<b>交互</b>一起裁掉（被裁区域点不到），这与 WinUI 的
    /// <c>UIElement.Clip</c> 同侧，而与 iOS 的"看得见但点不到"相反。
    /// </para>
    ///
    /// <para>
    /// <b>与 GTK3 的对照</b>：GTK3 的 clip 是"没声明就自动等于 allocation"（免费且不可关），
    /// GTK4 把它换成了一个显式属性且<b>默认反过来</b>（不裁）。所以这一行代码在 GTK4 上是
    /// 真正<em>启用</em>裁剪，在 GTK3 上则是无事可做 —— 两个桥的 <c>SetClipToBounds</c>
    /// 注释方向相反是<b>如实的</b>，不要"顺手统一"。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>未跑窗口验证</b>：本机只有"绑定里 <c>SetOverflow</c> 存在 + 官方 enum 原文"
    /// 两条依据，没有真窗口实测（GTK4 样例可以起来，见 skill 的运行姿势）。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        if (_clipToBounds == clipToBounds) return;
        _clipToBounds = clipToBounds;

        if (PlatformView?.View is { } widget)
            widget.SetOverflow(clipToBounds ? Overflow.Hidden : Overflow.Visible);
    }

    // 最近一次下发的光标形状。
    CursorShape? _cursor;

    /// <summary>
    /// <see cref="IView.Cursor"/> 的 GTK4 落地：<see cref="Gdk.Cursor"/>。
    /// </summary>
    void ICursorSetter.SetCursor(CursorShape shape)
    {
        if (_cursor == shape) return;
        _cursor = shape;

        if (Layout.From(PlatformView?.View) is { } host)
        {
            var name = MapCursor(shape);
            host.Widget.SetCursor(Gdk.Cursor.NewFromName(name, null));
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

    // 与 WindowHandler 同样的问题：gtk_style_context_add_provider 只做「插入」不做「替换」，
    // 每次重新映射都新挂一个 provider 会让 cascade 单调增长、旧样式一直留在表里
    // （同优先级下后加入者优先，最终生效的取决于插入顺序）。
    // 所以由 Handler 持有当前 provider，重挂前先 RemoveProvider 再 Dispose。
    CssProvider? _backgroundProvider;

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
    /// <see cref="IView.Background"/> 的 GTK4 落地：生成一段 CSS 应用到这个 Box 上。
    ///
    /// GTK4 里"给容器设底色"没有直接的属性（不像 WinUI 有 <c>Panel.Background</c>），
    /// 标准做法就是 CSS。CSS 的填充能力比原生属性强得多，所以这里是本框架里
    /// <b>Brush 支持得最完整</b>的一条路。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>background-color</c>。</item>
    /// <item><see cref="LinearGradientBrush"/> —— <c>background-image: linear-gradient(...)</c>
    /// （CSS 里渐变属于"图像"，不是"颜色"）。</item>
    /// <item><see cref="RadialGradientBrush"/> —— <c>background-image: radial-gradient(...)</c>，
    /// 椭圆半径与焦点都是原生语法，是本框架里唯一能完整表达径向渐变的平台。</item>
    /// <item><see cref="ImageBrush"/> —— <c>background-image: url("file:///…")</c>
    /// 加 <c>background-size</c> / <c>-position</c> / <c>-repeat</c>。
    /// <b>只支持 <see cref="ImageSource.Path"/> 来源</b>；取舍与实测取证见 GTK3 侧
    ///（两边 CSS 文本逐字一致，那边的结论直接适用，不要在这里各写一份）。</item>
    /// <item>其余形态 —— <b>降级为不干预</b>，
    /// 撤下之前的 provider，交还主题默认外观。</item>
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
    /// <see cref="IBorder"/> 的 GTK4 落地：与背景<b>合并生成同一段 CSS</b>。
    ///
    /// <para>
    /// 实现与 GTK3 侧逐条对应（GTK4 用 <c>Gtk.CssProvider.New()</c> +
    /// <c>LoadFromString</c>，GTK3 用 <c>new CssProvider()</c> + <c>LoadFromData</c>，
    /// 其余 CSS 文本完全相同）：
    /// <list type="bullet">
    /// <item>纯色边框 → <c>border-style</c> + <c>border-width</c> + <c>border-color</c>。</item>
    /// <item>渐变边框 → <c>border-image</c>（会覆盖 <c>border-radius</c>，CSS 的固有限制）。
    /// 只支持<b>线性</b>渐变；<see cref="RadialGradientBrush"/> <b>降级不画</b>
    /// —— 理由与实测取证见 GTK3 侧 <c>SetBorder</c> 的文档（两边的 CSS 文本逐字一致，
    /// 所以那边的结论直接适用这边，不要在这里各写一份）。</item>
    /// <item><see cref="ImageBrush"/> → <b>降级不画</b>（贴图描边在 CSS 与原生九条路里
    /// 都没有对应语义；理由与取证见 GTK3 侧，此处不重复）。</item>
    /// <item>圆角 → <c>border-radius</c>（四值，顺序与 <see cref="CornerRadius"/> 一致）。</item>
    /// <item><b>不写 <c>box-sizing</c></b>（2026-09-15 修，实机踩到）—— GTK 的 CSS 是
    /// 一个子集，没有这个属性名，写了会抛
    /// <c>GLib.GException: 'box-sizing' is not a valid property name</c>；
    /// 而且 GTK 天然就是 border-box 语义，本来也不需要。详见 GTK3 侧同名方法的说明。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>GTK4 的宿主恰好是原生 <c>Gtk.Box</c></b>，所以这里的选择器用 <c>box</c>
    /// 就能命中（GTK3 那边因为宿主是自研 <c>Layout</c>，必须用 CSS class ——
    /// 那段"选择器静默不命中"的教训写在 GTK3 的 <c>BackgroundCssClass</c> 上）。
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
    /// "这个容器的整段外观 CSS"，边框是后加进来的。与 GTK3 侧保持一致。
    /// </para>
    /// </summary>
    void ApplyBackgroundCss()
    {
        if (PlatformView?.View is not { } box) return;

        var css = BuildHostCss(_background, _borderThickness, _borderBrush, _cornerRadius, _boxSize);
        if (css == _appliedCss) return;
        _appliedCss = css;

        var styleContext = box.GetStyleContext();

        // 先撤下上一次的 provider。css 为 null 时就到此为止 = 不干预。
        if (_backgroundProvider is not null)
        {
            styleContext.RemoveProvider(_backgroundProvider);
            _backgroundProvider.Dispose();
            _backgroundProvider = null;
        }

        if (css is null) return;

        var provider = Gtk.CssProvider.New();
        provider.LoadFromString(css);
        styleContext.AddProvider(provider, (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        _backgroundProvider = provider;
    }

    /// <summary>
    /// 把填充与边框翻译成一段 GTK4 CSS；返回 <c>null</c> 表示"不干预"
    /// （背景与边框都不需要画）。
    ///
    /// <para>
    /// <b>与 GTK3 侧 BuildHostCss 的 CSS 文本有意保持逐字一致</b> ——
    /// 两个桥的差异只在"怎么把 CSS 交给 GTK"（API 不同）与"选择器怎么写"
    ///（GTK4 宿主是原生 <c>box</c>，GTK3 用 CSS class）。
    /// 渲染结果一致是这套设计的第一优先级，所以样式文本不各写一套。
    /// </para>
    ///
    /// <para>
    /// 各分支的选择理由（<c>border-image</c> 覆盖圆角、CSS 四值顺序、
    /// <b><c>box-sizing</c> 为什么不能写</b>）写在 GTK3 侧的详细注释里，此处不重复。
    /// </para>
    /// </summary>
    internal static string? BuildHostCss(
        Brush? background, Thickness borderThickness, Brush? borderBrush, CornerRadius cornerRadius, Size box,
        string selector = "box")
    {
        // —— 填充 ——
        string? backgroundCss = background switch
        {
            SolidColorBrush solid =>
                FormattableString.Invariant(
                    $"background-color: {CssGradientText.ToCssColor(solid.Color)};"),

            // 渐变在 CSS 里是 background-image，不是 background-color。
            // 同时把底色清成 transparent：否则主题给 box 的底色会透过带 alpha 的色标显出来。
            LinearGradientBrush gradient =>
                FormattableString.Invariant(
                    $"background-color: transparent; background-image: {CssGradientText.ToCssGradient(gradient, box)};"),

            // 径向渐变同样走 background-image。CSS 是唯一能完整表达它的后端：
            // 椭圆半径与焦点位置都有原生语法，所以这段不需要 box（相对坐标直搬）。
            RadialGradientBrush radial =>
                FormattableString.Invariant(
                    $"background-color: transparent; background-image: {CssGradientText.ToCssRadialGradient(radial, box)};"),

            // 贴图：background-image + 三条附属属性。整段文本由共享的 CssImageText 给出，
            // 与 GTK3 侧逐字一致（理由与全部取舍见 GTK3 同位注释，此处不重复）。
            //
            // 内存态来源（Bytes / Stream）与 GTK3 一样走"落临时文件"，而不是 data: URI ——
            // 本平台的 CSS <b>本来</b>能吃 data:（阶段四实测 20000 像素、与理论逐色一致），
            // 但那样两个 GTK 版本的可绘制范围就不同了。统一落文件，两侧的声明串才能继续逐字一致，
            // 这也是"八个平台画出同一个结果"这条第一优先的要求。
            ImageBrush image => CssImageText.ToGtkBackground(image),

            // null（不干预）与认不出的形态：不写填充相关的属性。
            _ => null,
        };

        // —— 边框 ——
        string? borderCss = null;
        if (borderBrush is not null && HasAnyThickness(borderThickness))
        {
            // CSS 的四值顺序是 上右下左，与 Thickness 的字段顺序不同 —— 按位置摆对。
            // 必须写成单个插值串：FormattableString 要求整体是一个字面量。
            string width = FormattableString.Invariant(
                $"{borderThickness.Top:0.###}px {borderThickness.Right:0.###}px {borderThickness.Bottom:0.###}px {borderThickness.Left:0.###}px");

            if (borderBrush.TryGetSolid(out var color))
            {
                // border-style 必须显式给 solid —— CSS 默认是 none，只设宽度和颜色什么都不会画。
                borderCss = FormattableString.Invariant(
                    $"border-style: solid; border-width: {width}; border-color: {CssGradientText.ToCssColor(color)};");
            }
            else if (borderBrush is LinearGradientBrush gradient)
            {
                // border-image 的 slice 取边框厚度（四边不等宽时取最大值，简写只收单值）。
                double slice = Math.Max(
                    Math.Max(borderThickness.Top, borderThickness.Right),
                    Math.Max(borderThickness.Bottom, borderThickness.Left));
                borderCss = FormattableString.Invariant(
                    $"border-style: solid; border-width: {width}; border-image: {CssGradientText.ToCssGradient(gradient, box)} {slice:0.###} / {slice:0.###}px;");
            }
        }

        // 圆角：只在真的有背景或边框时才写。
        // 这里**不再写 box-sizing** —— 原因与 GTK3 侧完全相同（GTK 不认这个属性名，
        // 且会因此抛 GLib.GException 把整段样式废掉），见方法上方的 <para>。
        string? shapeCss = null;
        if (backgroundCss is not null || borderCss is not null)
        {
            // 四值顺序 左上 右上 右下 左下 —— 与 CornerRadius 的字段顺序一致，可直搬。
            string radius = FormattableString.Invariant(
                $"{cornerRadius.TopLeft:0.###}px {cornerRadius.TopRight:0.###}px {cornerRadius.BottomRight:0.###}px {cornerRadius.BottomLeft:0.###}px");

            shapeCss = $"border-radius: {radius};";
        }

        if (backgroundCss is null && borderCss is null) return null;

        return $"{selector} {{ {backgroundCss}{borderCss}{shapeCss} }}";
    }

    /// <summary>
    /// 四边是否至少有一边为正。全零或全负都不画
    ///（CSS 不接受负的 border-width，透传会把整条规则连同 <c>border-radius</c> 一起丢掉）。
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
    /// 把当前三个边框值一次性转交给平台侧（三个键共用本函数）。
    /// 从 <c>virtualView</c> 重新取值的原因见 GTK3 同名成员。
    /// </summary>
    private static void MapBorder(IPanelHandler handler, IPanel view)
    {
        if (handler is not IBorderSetter setter) return;
        if (view is not IBorder border) return;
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

    protected override PlatformView<Box> CreatePlatformElement()
    {
        var widget = new Layout().Widget;
        return new PlatformView<Box>(widget, widget.Handle.DangerousGetHandle(), widget.Dispose);
    }

    protected override void ConnectHandler(IPanel virtualView, PlatformView<Box> platformView)
    {
        if (Layout.From(platformView.View) is { } host)
        {
            host.VirtualView = virtualView;

            if (virtualView is IPointerTarget pv)
            {
                _pointerView = pv;
                var widget = host.Widget;

                _motion = EventControllerMotion.New();
                _motion.OnEnter += Gtk4WeakSignal.WithArgs<PanelHandler, EventControllerMotion, EventControllerMotion.EnterSignalArgs>(this,
                    static (panel, _, e) => panel.Report(PointerPhase.Entered, e.X, e.Y));
                _motion.OnMotion += Gtk4WeakSignal.WithArgs<PanelHandler, EventControllerMotion, EventControllerMotion.MotionSignalArgs>(this,
                    static (panel, _, e) => panel.Report(PointerPhase.Moved, e.X, e.Y));
                _motion.OnLeave += Gtk4WeakSignal.For<PanelHandler, EventControllerMotion>(this, static (panel, _, _) => panel.Report(PointerPhase.Exited, 0, 0));
                widget.AddController(_motion);

                _click = GestureClick.New();
                _click.OnPressed += Gtk4WeakSignal.WithArgs<PanelHandler, GestureClick, GestureClick.PressedSignalArgs>(this,
                    static (panel, _, e) => panel.Report(PointerPhase.Pressed, e.X, e.Y));
                _click.OnReleased += Gtk4WeakSignal.WithArgs<PanelHandler, GestureClick, GestureClick.ReleasedSignalArgs>(this,
                    static (panel, _, e) => panel.Report(PointerPhase.Released, e.X, e.Y));
                widget.AddController(_click);

                _scroll = EventControllerScroll.New(EventControllerScrollFlags.BothAxes);
                _scroll.OnScroll += Gtk4WeakSignal.WithResult<PanelHandler, EventControllerScroll, EventControllerScroll.ScrollSignalArgs>(this,
                    static (panel, controller, e) => panel.ReportWheel(controller, e.Dx, e.Dy));
                widget.AddController(_scroll);
            }
        }
    }

    private void Report(PointerPhase phase, double x, double y)
    {
        if (_pointerView is not { } target || PlatformView?.View is not { } widget) return;
        var args = new PointerEventArgs(phase, PointerDeviceType.Mouse) { X = Dpi.ToDip(x, widget), Y = Dpi.ToDip(y, widget) };
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        switch (phase)
        {
            case PointerPhase.Entered: target.OnPointerEntered(args); break;
            case PointerPhase.Moved: target.OnPointerMoved(args); break;
            case PointerPhase.Exited: target.OnPointerExited(args); break;
            case PointerPhase.Pressed: target.OnPointerPressed(args); break;
            case PointerPhase.Released: target.OnPointerReleased(args); break;
        }
    }

    private bool ReportWheel(EventControllerScroll controller, double dx, double dy)
    {
        if (_pointerView is not { } target || PlatformView?.View is not { } widget) return false;
        var args = GtkScrollInput.Create(widget, controller, dx, dy);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        target.OnPointerWheelChanged(args);
        return args.Handled;
    }

    IPointerTarget? _pointerView;
    EventControllerMotion? _motion;
    GestureClick? _click;
    EventControllerScroll? _scroll;

    protected override void DisconnectHandler(IPanel virtualView, PlatformView<Box> platformView)
    {
        // 先撤下背景样式：这个 provider 挂在平台控件的 StyleContext 上，
        // 控件收到 Dispose 前不摘掉会留下一条悬挂引用。
        // 缓存也要一并作废 —— 否则下次连接时内容相同会被当成"已应用"而跳过。
        // 边框状态一并清掉：handler 可能被复用，留着会让下一轮带着上一轮的框。
        _appliedCss = null;
        _background = null;
        _borderBrush = null;
        _borderThickness = Thickness.Zero;
        _cornerRadius = CornerRadius.Zero;
        // 裁剪开关一并归零：下次连接会新建一个 Box（overflow 默认 Visible），
        // 若还留着上一轮的值，"值没变"的判断会在新控件上错误地早退、不写 overflow。
        _clipToBounds = null;
        if (_backgroundProvider is not null && platformView.View is { } widget)
        {
            widget.GetStyleContext().RemoveProvider(_backgroundProvider);
            _backgroundProvider.Dispose();
            _backgroundProvider = null;
        }

        if (Layout.From(platformView.View) is not { } host) return;
        host.VirtualView = null;
        host.SizeAllocated = null;
        _pointerView = null;
        _cursor = null;
        // The widget owns its controllers. A handler that connects again adds new ones.
        foreach (var controller in new EventController?[] { _motion, _click, _scroll })
            if (controller is not null) host.Widget.RemoveController(controller);
        _motion = null;
        _click = null;
        _scroll = null;
        host.Clear();
    }

    private static Layout? GetHost(IPanelHandler? handler) => Layout.From(handler?.PlatformView?.View);

    private static void MapSize(IPanelHandler handler, IPanel view) => GetHost(handler)?.Widget.QueueResize();

    private static void MapAdd(IPanelHandler handler, IPanel view, object? args)
    {
        if (args is not LayoutChildChange change || GetHost(handler) is not { } host ||
            change.Child.Handler?.PlatformView?.View is not Widget child) return;
        host.Add(child, change.Index);

        // ⚠️ 子视图的首个 SetFrame 可能先于这步 Add 到达（挂载晚于排布）——那一刻本宿主还
        // 接纳不了它，帧被 SetChildFrame 的"路径错误"闸门静默丢弃；此后 Core 的三道早退闸门
        // 看到"槽位没变"就永不重发，子树整体不可见（GTK4 实测：整页内容消失，快照警告
        // "without a current allocation"）。清掉子视图自己的 arrange 有效性，强制下一趟重排
        // 把帧重发一次 —— 与 Android 桥的 RefreshChildFrame 同一修法。
        if (change.Child is IView invalidatable) invalidatable.InvalidateArrange();
    }

    private static void MapRemove(IPanelHandler handler, IPanel view, object? args)
    {
        if (args is LayoutChildChange change && GetHost(handler) is { } host &&
            change.Child.Handler?.PlatformView?.View is Widget child) host.Remove(child);
    }

    private static void MapClear(IPanelHandler handler, IPanel view, object? args) => GetHost(handler)?.Clear();

    private static void MapSetFrame(IPanelHandler handler, IPanel view, object? args)
    {
        if (args is not Rect frame || GetHost(handler) is not { } host) return;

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
        GtkFrameHosts.From(host.Widget.Parent)?.SetChildFrame(host.Widget, frame);
    }
}
