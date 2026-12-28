using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Media;
using IPopupHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPopup, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Native.Gtk.Popover>>;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// Core <see cref="IPopup"/> 的 GTK3 落地：原生 <c>Gtk.Popover</c>。
///
/// <para>
/// ⚠️ <b>与 GTK4 同名文件的两个实质差异</b>（API 不同，别照抄那边）：
/// <list type="number">
/// <item><b>没有 <c>autohide</c></b>。GTK4 的 <c>gtk_popover_set_autohide()</c>
/// 在 GTK3 不存在，GTK3 的 popover 只有 <c>modal</c>。普通 Popup 的"轻量关闭"用
/// <c>SetModal(!StaysOpen)</c> —— 这正是 GTK3 自己的下拉框（GTK 3.20+ 的
/// <c>GtkComboBox</c>）用的手法，是本平台的地道做法。
/// 代价要说清楚：GTK3 的 modal <b>会挡住其余输入</b>（有模态背景），
/// 而 GTK4 的 autohide 不会。同一个 <c>StaysOpen = false</c> 在两个 GTK 版本上
/// 手感不同。绘制弹层由 Core 管理整个弹层族的关闭和焦点交接，始终使用非模态宿主。</item>
/// <item><b>内容用 <c>Add()</c> 而不是 <c>SetChild()</c></b>：GTK3 的 popover 是
/// <c>Gtk.Bin</c>（单子容器），GTK4 才改成 <c>child</c> 属性。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>本平台对契约的兑现程度</b>：
/// <list type="bullet">
/// <item>四条边（Bottom/Top/Left/Right）→ <c>SetPosition</c>，<b>完全支持</b>。</item>
/// <item><see cref="PopupPlacement.Relative"/> / <see cref="PopupPlacement.Center"/> →
/// <b>不支持</b>，降级为 <see cref="PopupPlacement.Bottom"/>（GTK3 同样只认四条边）。</item>
/// <item><see cref="IPopup.HasArrow"/> → <b>本平台不读</b>：GTK3 没有
/// <c>has-arrow</c> 属性（GTK4 才有），箭头由主题自行决定。按契约"缺键不映射"静默忽略。</item>
/// <item><see cref="IPopup.FlipOnOverflow"/> → <b>本平台不读</b>：GTK3 放不下时自行翻转。</item>
/// <item><see cref="IPopup.HorizontalOffset"/> / <see cref="IPopup.VerticalOffset"/> →
/// 通过平移 <c>PointingTo</c> 矩形实现（见 <see cref="MapOpen"/> 的注释）：
/// GTK3 <b>没有</b> <c>gtk_popover_set_offset</c>，那是 GTK4 才加的 API。
/// 语义与另七桥一致 —— 屏幕轴向原始有符号偏移（x 右、y 下）。</item>
/// <item><b>透明背景</b> → <b>支持</b>（2026-09-18 补）：填充照旧落内容根；填充不保证
/// 不透明时把 popover 宿主自身的主题底色一并清掉（context 级 CSS + 专属 class），
/// 让"内容根透明"真的透出浮层后面。见 <see cref="ApplyPopoverTransparentCss"/> 的段注释。</item>
/// <item><b>宿主描边的显隐</b> → <b>支持</b>（2026-09-18 补，见
/// <see cref="IPopupBorderSetter"/>）：GTK3 的 popover 由主题给一圈 1px 描边，
/// 而 WinUI / Android / Wasm 的原生浮层自己什么都不画 —— 内容根自己画了
/// <c>Border</c> 时这里会多出第二圈线。<c>SetBorderVisible(false)</c>
/// 把这圈线去掉（context 级 CSS + 专属 class），各平台观感由此拉齐。</item>
/// </list>
/// </para>
/// </summary>
public class PopupHandler : ViewHandler<IPopup, PlatformView<Native.Gtk.Popover>>, IPopupHandler, IBackgroundSetter, IPopupBorderSetter
{
    // 存成字段是为了 Disconnect 时能精确摘掉 —— GTK 的信号委托不按值去重，
    // 每次 new 一个 lambda 去 -= 摘不掉，会留下悬挂回调。
    UIntPtr _onClosed, _drawn;

    public PopupHandler() : base(PopupMapper, PopupCommandMapper) { }

    public static IPropertyMapper<IPopup, IPopupHandler> PopupMapper = new PropertyMapper<IPopup, IPopupHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IPopup.Child)] = MapChild,
    };

    public static ICommandMapper<IPopup, IPopupHandler> PopupCommandMapper = new CommandMapper<IPopup, IPopupHandler>(ViewHandler.ViewCommandMapper)
    {
        [PopupCommands.Open] = MapOpen,
        [PopupCommands.Close] = MapClose,
        [nameof(IPopup.IsPopupSupported)] = MapIsPopupSupported,
        // ⚠️ 浮层**必须**自己接 SetFrame：Gtk.Popover 只按"子控件的自然尺寸"定大小，
        // 而本桥的容器宿主没有尺寸请求 —— 不接这一条，浮层会被量成一小条，
        // 内容全落在裁剪区外，表现就是"浮层开了但里面什么都没有"。
        // 窗口没有这个问题：窗口大小由平台给，内容宿主铺满即可。
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<Native.Gtk.Popover> CreatePlatformElement()
    {
        // GTK3 的 gtk_popover_new() 收 relative_to 参数；这里先传 null，
        // 真正的锚点在 Open 时用 RelativeTo 属性设 —— 浮层可以在不同锚点间复用。
        // ⚠️ 与 GTK4 侧的差别：自维护绑定的 Widget.Handle 直接就是 IntPtr，
        // 而 GTK4 侧给的是 HandleRef（要 .DangerousGetHandle()）。别照抄那边。
        Native.GtkThread.Initialize();
        var popover = new Native.Gtk.Popover();
        return new GtkPlatformView<Native.Gtk.Popover>(popover);
    }

    protected override void ConnectHandler(IPopup virtualView, PlatformView<Native.Gtk.Popover> platformView)
    {
        // 关闭必须回报给 Core —— 否则 IPopup.IsOpen 一直停在 true，
        // 下一次 Open() 被"幂等"挡住，浮层从此再也打不开。
        // ⚠️ `PlatformView<T>.View` 声明为 `T?`（`base.View as T`），解引用前必须守卫 ——
        // 本仓八个桥一律写 `if (platformView.View is { } x)`，直接 `.View.` 在 Debug 下是 CS8602 错误。
        if (platformView.View is not { } popover) return;

        _onClosed = Native.Callbacks.ConnectSimple(popover.Handle, "closed",
            new Native.Callbacks.Operation((_, _) => virtualView.OnClosed(EventArgs.Empty), GtkPeers.Report), after: true);
        try { _drawn = popover.OnDraw(ReportPlacement, GtkPeers.Report); }
        catch { popover.Disconnect(_onClosed); _onClosed = UIntPtr.Zero; throw; }

        // 描边显隐要在这里补一次：本能力不是依赖属性，装配时没有映射通道会把它重放一遍
        //（透明底那边靠 SetBackground 映射自动重放，本能力没有对应的键）。
        // 平台视图可能是刚新建的（旧 popover 上挂过的 provider 随之消失），所以必须重挂。
        ApplyPopoverBorderlessCss(popover, !_borderVisible);
    }

    protected override void DisconnectHandler(IPopup virtualView, PlatformView<Native.Gtk.Popover> platformView)
    {
        // 先摘字段、再解引用原生控件：即使此刻取不到控件，委托字段也必须清掉 ——
        // 否则 handler 被复用到下一个视图时还挂着上一轮的 lambda。
        var closed = _onClosed;
        var drawn = _drawn;
        _onClosed = _drawn = UIntPtr.Zero;
        if (platformView.View is not { } popover || popover.LiveHandle == IntPtr.Zero) return;
        popover.Disconnect(closed);
        popover.Disconnect(drawn);

        // 透明底 provider 与 class 一并撤掉，交还主题默认外观 ——
        // handler 被复用或销毁后，旧样式不能还挂在 popover 上。
        ApplyPopoverTransparentCss(popover, clear: false);

        // 描边那组同样撤干净，并把"不干预"这一初值还回去 ——
        // 否则 handler 被复用到下一个浮层时，上一轮的"无描边"会悄悄留在新浮层上。
        ApplyPopoverBorderlessCss(popover, borderless: false);
        _borderVisible = true;

        popover.Modal=false;
        popover.Hide();
        if (popover.Child != IntPtr.Zero) popover.Remove(popover.Child);
    }

    static Native.Gtk.Popover? GetPopover(IPopupHandler? handler) => handler?.PlatformView?.View;

    static Widget? GetWidget(IViewHandler? handler) => handler?.PlatformView?.View as Widget;
    private void ReportPlacement()
    {
        if (VirtualView is not IPopup { IsOpen:true } view || view is not IPopupPlacementFeedback ||
            GetWidget(view.Child?.Handler) is not { } child || Native.Abi.gtk_widget_get_mapped(child.Handle) == 0 || GetWidget(view.PlacementTarget?.Handler) is not { } anchor ||
            !Native.Gtk.Allocation.Translate(child.Handle, anchor.Handle, 0, 0, out var x, out var y)) return;
        PopupPlacementFeedback.Report(view,new Rect(Dpi.ToDip(x,anchor),Dpi.ToDip(y,anchor),Dpi.ToDip(Native.Abi.gtk_widget_get_allocated_width(child.Handle),anchor),Dpi.ToDip(Native.Abi.gtk_widget_get_allocated_height(child.Handle),anchor)));
    }
    // —— 背景填充：浮层自己没有表面，画在内容根上（2026-09-18 补）——
    //
    // 八个平台的原生浮层**都没有"自己的背景槽"**：浮层不进视觉树、本体不画任何东西，
    // 背景一律由**内容**承担（WinUI 的原生 Popup 甚至是 FrameworkElement 而不是 Control，
    // 连 Background 属性都不存在）。所以 `IPopup.Background` 的落点只能是**浮层内容根**，
    // 与 WindowHandler 那条"窗口没有 Background 就画在内容根上"是同一条处置。
    //
    // 实现上**不重做一遍画刷换算**，而是把填充**转交给内容根自己的 handler** ——
    // 内容根是容器时它本来就声明了 IBackgroundSetter（八平台 PanelHandler 都声明），
    // 于是零换算、零第二份实现，还顺带继承了它那套本平台特有的处理
    //（圆角填充叠加层、alpha 降级、渐变/贴图能力差异……自己重写一遍必然漏掉其中几样）。
    // 这与 WindowHandler 里"复用面板侧那一个转换出口……不留第二份实现，
    // 避免又出现'一边支持一边不支持'"是同一条理由。
    //
    // 边界：内容根不是容器、或它的 handler 不支持背景时静默不生效 ——
    // 与 WindowHandler 的"内容根不是 Panel 就返回"完全同款。
    // 语义提醒：`Popup.Background` 与内容根自己的 `Background` 因此是**同一个出口**
    //（后设的压过先设的），二者不要同时用。
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        ApplyContentBackground(VirtualView as IPopup);

        // 浮层宿主（popover）自己的主题底色会透出来挡住透明 —— 见 ApplyPopoverTransparentCss。
        ApplyPopoverTransparentCss(PlatformView?.View, NeedsTransparentHost(brush));
    }

    static void ApplyContentBackground(IPopup? view)
    {
        if (view is null) return;
        if (view.Child?.Handler is IBackgroundSetter setter) setter.SetBackground(view.Background);
    }

    // —— 浮层宿主的透明底（2026-09-18 补，"透明背景"缺口）——
    //
    // 背景（含透明填充）画在内容根上（见上面 ApplyContentBackground），但 popover 自身
    // 还有主题给的底色 —— 内容根透明时透出来的是主题底，不是浮层后面的东西。
    // 所以"透明"要成立，必须把 popover 宿主自己的底色一并清掉。
    //
    // 触发时机由 NeedsTransparentHost 判定：只有"内容根不保证铺满不透明"的填充才清底
    //（透明 / 半透明纯色、一切渐变与贴图）；纯不透明纯色时主题底反正看不见，不干预 ——
    // 保留主题的圆角、阴影等外观。Background 为 null（"不干预"语义）同样不动主题。
    //
    // ★ 为什么用 context 级 provider 就够（与 GTK4 侧的 display 级不同）：
    // GTK3 的 popover 把可见表面（含箭头）画在 popover 节点**自己**的
    // StyleContext 上（gtk_render_background 画的就是它），context 级 provider 能命中；
    // 而 GTK4 的表面画在子节点 <c>popover > contents</c> 上，context 级命中不了 ——
    // 那边必须 display 级 + 子节点选择器。两个桥的差异与 PanelHandler 的
    // "GTK4 原生 box / GTK3 自研 Layout" 同款：同一段语义，两套 API。
    //
    // 选择器用 class（.mxui-popup-transparent）而不是裸 <c>popover</c>：GTK3 这边有过
    // "选择器静默不命中"的教训（见 PanelHandler.BackgroundCssClass）—— class 打在
    // 要作用的控件身上，不赌节点路径怎么拼。
    //
    // 降级边界（写明"做不到"的部分）：浮层的阴影与描边不在本处理的干预范围内 ——
    // 清了它们等于接管整套 popover 外观，超出"透明背景"的本意。

    /// <summary>给本浮层打的专属 class，把规则收窄到本浮层（不影响其他 popover）。</summary>
    internal const string TransparentCssClass = "mxui-popup-transparent";

    /// <summary>
    /// 清底规则：<c>background-image: none</c> 一并写 —— 有的主题底色走 background-image（渐变）。
    /// </summary>
    const string TransparentCss =
        "popover.mxui-popup-transparent { background-color: transparent; background-image: none; }";

    // context 级 provider。存字段为了精确摘除 —— gtk_style_context_add_provider
    // 只做"插入"不做"替换"，只加不摘会让 cascade 单调堆积（与 PanelHandler 同一条纪律）。
    Native.CssProvider? _popoverBackgroundProvider;

    /// <summary>
    /// 判定这份填充是否要求清掉浮层宿主自己的底色。判定规则与降级说明见上面的段注释。
    /// </summary>
    static bool NeedsTransparentHost(Brush? brush) => brush switch
    {
        null => false,
        SolidColorBrush solid => solid.Color.A != 255,
        _ => true,
    };

    /// <summary>
    /// 挂上 / 摘下"浮层宿主透明底"。popover 由调用方传入而不是内部取 PlatformView ——
    /// 断开连接时基类已把 PlatformView 置空（与 WindowHandler 同一条坑）。
    /// </summary>
    void ApplyPopoverTransparentCss(Native.Gtk.Popover? popover, bool clear)
    {
        if (popover is null) return;

        var styleContext = Native.StyleContext.Get(popover.Handle);

        // 先摘：provider 不摘会跨 handler 复用残留（见字段注释）。
        if (_popoverBackgroundProvider is not null)
        {
            _popoverBackgroundProvider.Dispose();
            _popoverBackgroundProvider = null;
        }

        if (clear)
        {
            if (!styleContext.HasClass(TransparentCssClass)) styleContext.AddClass(TransparentCssClass);

            var provider = new Native.CssProvider();
            provider.LoadFromData(TransparentCss);
            styleContext.AddProvider(provider, StyleProviderPriority.Application);
            _popoverBackgroundProvider = provider;

            // AddProvider 未必让重绘同步落到本帧上（与 ScrollViewerHandler 同一条实测经验）。
            popover.QueueDraw();
        }
        else if (styleContext.HasClass(TransparentCssClass))
        {
            styleContext.RemoveClass(TransparentCssClass);
        }
    }

    // —— 浮层宿主描边的显隐（2026-09-18 补，"各平台观感统一"缺口）——
    //
    // 背景（含透明填充）与描边是两件事，本段只管后者，所以与上面那段各挂一个 provider。
    // GTK3 的 popover 由主题给一圈 1px 描边（Adwaita 的 popover 规则），
    // 而 WinUI / Android / Wasm 的原生浮层自己什么都不画 —— 内容根自己画了 Border 的界面
    // （Sample 的 PopupWindow 正是如此）在 GTK 上会多出第二圈线。
    //
    // ★ 为什么两组 CSS 能同挂一个 StyleContext：它们碰的是<b>不相交</b>的属性组
    //（background-* vs border-*）。CSS 的 cascade 只在"同一个属性被两条规则同时声明"
    // 时才需要分优先级，这里不存在那种冲突，所以两个 provider 都用 Application 优先级即可 ——
    // 不必靠优先级去"压过"对方。
    //
    // ★ 为什么默认不动它：那圈线是平台自己的视觉语言，框架不擅自替用户改写 ——
    // 与"色键透明必须 opt-in"（见 WinForms PopupExtensions.SetTransparencyKey）同一条纪律。
    // 不调用 SetPopupBorderVisible = 主题原样。
    //
    // 降级边界（写明"做不到"的部分）：本处理清的是<b>宿主自己画的那圈轮廓</b> ——
    // 描边，以及主题与描边同源的那道阴影。更深的主题装饰不在干预范围内。
    //
    // ★ 阴影为什么必须一起清：GTK3 的 Adwaita 主题里
    // <c>popover.background { box-shadow: 0 1px 2px rgba(0, 0, 0, 0.3); }</c>
    // 那道阴影的偏移是<b>向下</b>的 —— 只清 border 时它会单独留在浮层底部，
    // 看上去仍是一道"底边"（与 GTK4 侧同一条理由，见那里的注释）。

    /// <summary>描边显隐的专属 class，把规则收窄到本浮层（不影响其他 popover）。</summary>
    internal const string BorderlessCssClass = "mxui-popup-borderless";

    /// <summary>
    /// 清描边与阴影的规则。
    ///
    /// <para>
    /// <b>只写 popover 自己就够</b>：GTK3 的 Adwaita 主题把描边画在
    /// <c>popover.background</c> <b>自身</b>上（原文
    /// <c>.csd popover.background, popover.background { border: 1px solid #686868; border-radius: 9px; }</c>），
    /// 与 GTK4 画在 <c>&gt; contents</c> / <c>&gt; arrow</c> 子节点上不同 ——
    /// 那边必须覆盖三层，这里不需要（见 GTK4 同名的注释）。
    /// </para>
    ///
    /// <para>
    /// <c>border-style: none</c> 是<b>必需</b>的那一条 ——
    /// 只把宽度写成 0 时，部分主题仍会按 style 保留边框占位（表现为内容被挤进来一点）。
    /// </para>
    /// </summary>
    const string BorderlessCss =
        "popover.mxui-popup-borderless { border-style: none; border-width: 0; box-shadow: none; }";

    // context 级 provider。与透明底那个<b>分开存</b> —— 两者的生命周期独立，
    // 合成一个字段会让"只关描边"的调用把透明底一起摘掉（反之亦然）。
    Native.CssProvider? _popoverBorderProvider;

    // 最近一次下发的描边显隐。留字段是为了重连时能补上 ——
    // 本能力不是依赖属性，没有"装配时自动重放一遍"的映射通道（见 Popup.SetBorderVisible 的注释），
    // 只能自己记着。初值 true = 不干预（主题原样），与"没调用过本能力"同义。
    bool _borderVisible = true;

    /// <summary>
    /// 挂上 / 摘下"浮层宿主无描边"。popover 由调用方传入而不是内部取 PlatformView ——
    /// 断开连接时基类已把 PlatformView 置空（与 WindowHandler 同一条坑）。
    /// </summary>
    void ApplyPopoverBorderlessCss(Native.Gtk.Popover? popover, bool borderless)
    {
        if (popover is null) return;

        var styleContext = Native.StyleContext.Get(popover.Handle);

        // 先摘：provider 不摘会跨 handler 复用残留（见字段注释）。
        if (_popoverBorderProvider is not null)
        {
            _popoverBorderProvider.Dispose();
            _popoverBorderProvider = null;
        }

        if (borderless)
        {
            if (!styleContext.HasClass(BorderlessCssClass)) styleContext.AddClass(BorderlessCssClass);

            var provider = new Native.CssProvider();
            provider.LoadFromData(BorderlessCss);
            styleContext.AddProvider(provider, StyleProviderPriority.Application);
            _popoverBorderProvider = provider;

            // AddProvider 未必让重绘同步落到本帧上（与 ScrollViewerHandler 同一条实测经验）。
            popover.QueueDraw();
        }
        else if (styleContext.HasClass(BorderlessCssClass))
        {
            styleContext.RemoveClass(BorderlessCssClass);
        }
    }

    /// <summary>
    /// <see cref="IPopupBorderSetter"/> 的 GTK3 落地：把宿主的描边清掉 / 交还主题。
    /// 本平台的 popover 确实自带描边，所以这里<b>不是</b>降级实现。
    /// </summary>
    void IPopupBorderSetter.SetPopupBorderVisible(bool visible)
    {
        _borderVisible = visible;
        ApplyPopoverBorderlessCss(PlatformView?.View, !visible);
    }

    /// <summary>把浮层内容挂进原生 popover（GTK3 的 popover 是 Bin，用 Add）。</summary>
    static void MapChild(IPopupHandler handler, IPopup view)
    {
        if (GetPopover(handler) is not { } popover) return;
        if (GetWidget(view.Child?.Handler) is not { } widget) return;

        // Bin 只允许一个子控件：先摘掉旧的再挂新的，否则 GTK 会警告并拒绝。
        var oldChild = popover.Child;
        if (oldChild != IntPtr.Zero)
        {
            if (oldChild == widget.Handle) return;
            popover.Remove(oldChild);
        }

        popover.Add(widget.Handle);

        // 内容换了（或首次挂上），把浮层的背景补交给新的内容根。
        // 必须补这一下：Background 可能**早于** Child 被设（全局 ViewMapper 的键
        // 排在 PopupMapper 自己的键之前），那一刻内容根还不存在，值会被丢掉。
        ApplyContentBackground(view);
    }

    /// <summary>
    /// 把 Core 量出来的浮层尺寸落成内容控件的尺寸请求。
    ///
    /// <para>
    /// <b>为什么非它不可</b>：GTK 的定位模型是"父容器决定子元素位置"，
    /// 而 <see cref="Popover"/> 不是 <see cref="IGtkFrameHost"/> —— 它是原生控件，
    /// 既改不了也登记不进去。于是内容控件的 <c>SetFrame</c> 走到
    /// <c>GtkFrameHosts.From(parent)?.SetChildFrame(...)</c> 时拿到 <c>null</c>，
    /// <b>整帧被静默丢弃</b>：尺寸没落下去，<c>Layout.OnSizeAllocated</c>
    /// 拿到的还是 popover 按"自然尺寸"给的那一小条，子控件全被裁在外面。
    /// 这正是"浮层打开了、里面却空无一物"的来源 —— 与 GTK4 / Wasm 两桥同源。
    /// </para>
    ///
    /// <para>
    /// <b>为什么这里可以自己写 <c>SetSizeRequest</c></b>：本桥的
    /// <see cref="GtkViewLayout.ApplyFrame(Gtk.Widget, Rect)"/> 本来就是
    /// "尺寸写在自己身上 + 位置交给父容器"这条分工，容器宿主自己并不记账尺寸
    /// （它没有 GTK4 那个 <c>SetContentSize</c> 通道）。所以这里补上尺寸请求即可，
    /// 与 <c>ButtonHandler.MapSetFrame</c> 同一条路、同一套 <see cref="Dpi"/> 换算。
    /// </para>
    ///
    /// <para>
    /// <b>只写尺寸、不写位置</b>：内容在浮层里的位置由 <see cref="Popover"/> 自己给（就是 0,0），
    /// 不由 Core 指定 —— 与 GTK4 桥同名方法同一立场。
    /// </para>
    /// </summary>
    static void MapSetFrame(IPopupHandler handler, IPopup view, object? args)
    {
        if (args is not Rect frame) return;
        if (GetWidget(view.Child?.Handler) is not { } child) return;
        ((PopupHandler)handler).ApplyContentFrame(child, frame);
    }

    internal void ApplyContentFrame(Widget child, Rect frame)
    {
        // The popover owns placement. Keep the logical origin when rounding its extent.
        var (_, _, w, h) = Layout.RoundFrame(frame, Dpi.FactorOf(child));
        if (w <= 0 || h <= 0) return;

        Native.Abi.gtk_widget_set_size_request(child.Handle, w, h);

        // ⚠️ 关键陷阱（2026-09-18 实测取证）：GTK3 的 <c>GtkPopover</c> 的窗口大小
        // 走它**自己**的 <c>get_preferred_width/height</c> 决定，而那个实现里有
        // 这样的分支：
        //
        //   if (child != NULL && gtk_widget_get_visible (child))
        //       gtk_widget_get_preferred_width (child, ...)
        //   else
        //       *minimum = *natural = 0;
        //
        // ——只要子节点还没被 <c>show</c> 过（"可见"），弹窗自己的最小/自然宽度就是 0，
        // <c>Popup()</c> 拿到 0 后用 gdk_window_resize 把窗口直接定成接近 0 大小。
        // 实测：<c>popover.Alloc=1×1, child.WxH=291×258</c>，弹窗根本没看子节点。
        //
        // 而 <c>gtk_popover_set_preferred_width</c> 这个函数在 GTK3 3.24 里<b>不存在</b>
        // （仅 GTK4 有类似 API，且名字不同）—— GtkSharp3 也没把"弹窗自身 preferred size"
        // 翻译成 C# 属性（搜 GtkSharp.dll 仅找到 <c>GetPreferredWidth</c> vfunc 回调、
        // 与弹窗无关）。绕过去的路有两条，<b>缺一不可</b>：
        //   (a) 让子节点先于 <c>Popup()</c> 被 show（让 get_preferred 那个分支能走到子节点）；
        //   (b) <c>Popup()</c> 之后直接把 <c>GdkWindow</c> 拽到对的尺寸
        //       （避免 GTK3 把首次量到的 0 缓存、不再重算）。
        // (a) 在这里做；(b) 在 MapOpen 里做。
        Native.Abi.gtk_widget_show_all(child.Handle);

        // 把测出来的尺寸记到字段里，给 MapOpen 用 —— 两条路都要拿到这份数据。
        _popupW = w;
        _popupH = h;
    }

    // GTK3 弹层窗口的实际尺寸（应用像素）。被 MapSetFrame 写入、MapOpen 读出来用。
    // 仅在 GTK3 这条桥上需要：因为只有 GTK3 的 popover 把首次 preferred 缓存住，
    // 不主动 resize 就再也不会长对。
    int _popupW;
    int _popupH;

    static void MapOpen(IPopupHandler handler, IPopup view, object? args)
    {
        if (GetPopover(handler) is not { } popover) return;

        // Without an anchor, leave the popup closed. Only OnOpened acknowledges success.
        if (GetWidget(view.PlacementTarget?.Handler) is not { } anchor) return;

        // ⚠️ 旧版 GtkSharp3 把这些都暴露成**属性**而不是 set_xxx 方法
        //（GTK4 侧才统一成 SetXxx），所以这里是赋值不是调用。
        popover.RelativeTo = anchor.Handle;
        popover.Position = (int)ToPositionType(view.Placement);

        // 偏移：GTK3 **没有** <c>gtk_popover_set_offset</c>（那是 GTK4 才加的 API，
        // 在 <c>libgtk-3-0.dll</c> 里搜不到这个符号）。能用的等价物是
        // <c>gtk_popover_set_pointing_to</c> —— 它收一个"相对锚点控件"的矩形，
        // 浮层会指向这个矩形；把矩形整体平移 offset，浮层就跟着挪，
        // 效果与另七桥的 offset 一致（屏幕轴向：x 右、y 下）。
        // 不设时 GTK3 默认指向锚点的整个 allocation，即 offset = (0,0)。
        // 单位是 GTK 应用像素 —— Core 给的是 DIP，必须过 <see cref="Dpi"/>。
        var dx = Dpi.ToPixel(view.HorizontalOffset, anchor);
        var dy = Dpi.ToPixel(view.VerticalOffset, anchor);
        if (view is IPopupAnchorBounds { AnchorBounds: Rect bounds })
            popover.PointTo(dx + Dpi.ToPixel(bounds.X, anchor), dy + Dpi.ToPixel(bounds.Y, anchor),
                Math.Max(1, Dpi.ToPixel(bounds.Width, anchor)), Math.Max(1, Dpi.ToPixel(bounds.Height, anchor)));
        else popover.PointTo(dx, dy, Native.Abi.gtk_widget_get_allocated_width(anchor.Handle), Native.Abi.gtk_widget_get_allocated_height(anchor.Handle));

        // 绘制菜单用 Tab 退出时，Core 已把焦点交给下一项。
        // GtkPopover 的模态抓取会在此后重新激活正在关闭的菜单。
        popover.Modal = view is not IPopupDrawingSurface && !view.StaysOpen;

        if (!view.IsOpen)
        {
            // Drawing templates already animate their content. GtkPopover.Popup adds
            // a second native transition and retains a modal grab while popping down.
            if(view is IPopupDrawingSurface)popover.Show();else popover.Popup();
        }

        // (b) 路径：<c>Popup()</c> 之后直接把 <c>GdkWindow</c> 拽到对的尺寸。
        // （理由见 <c>MapSetFrame</c> 的注释 —— GTK3 的弹层把首次量到的小尺寸缓存住，
        // 不主动 resize 就再也不会长对。）
        var self = (PopupHandler)handler;
        // 用 <c>Window</c> 而不是 <c>GdkWindow</c>：后者在 GtkSharp3 里标了过时
        //（CS0618，"Replaced by Window property"），两者返回同一个 Gdk.Window。
        if (self._popupW > 0 && self._popupH > 0)
            popover.Resize(self._popupW, self._popupH);

        view.OnOpened(EventArgs.Empty);
        ((PopupHandler)handler).ReportPlacement();
    }

    static void MapClose(IPopupHandler handler, IPopup view, object? args)
    {
        // Popdown 会触发 Closed → 回到 OnClosed，Core 的状态由那条路径清。
        // 这里不再手动调一次，避免 Closed 事件被发两遍。
        if(GetPopover(handler) is not { } popover)return;
        if(view is IPopupDrawingSurface)
        {popover.Modal=false;popover.Hide();view.OnClosed(EventArgs.Empty);}
        else popover.Popdown();
    }

    static void MapIsPopupSupported(IPopupHandler handler, IPopup view, object? args)
    {
        if (args is not PopupSupportRequest request) return;
        request.TrySetResult(true);
    }

    /// <summary>
    /// 把契约的放置档位翻译成 GTK3 的 <c>PositionType</c>。
    /// 与 GTK4 侧同一个降级策略：只认四条边，其余落到 <c>Bottom</c>。
    /// </summary>
    static PositionType ToPositionType(PopupPlacement placement) => placement switch
    {
        PopupPlacement.Top => PositionType.Top,
        PopupPlacement.Left => PositionType.Left,
        PopupPlacement.Right => PositionType.Right,
        _ => PositionType.Bottom,
    };
}
