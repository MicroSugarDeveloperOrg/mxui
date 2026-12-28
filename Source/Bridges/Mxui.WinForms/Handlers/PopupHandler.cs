using IPopupHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPopup, MicroSugar.Mxui.PlatformView<System.Windows.Forms.ToolStripDropDown>>;
using WinFormsColor = System.Drawing.Color;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// Core <see cref="IPopup"/> 的 WinForms 落地：原生
/// <c>System.Windows.Forms.ToolStripDropDown</c> + <c>ToolStripControlHost</c>。
/// 自绘表面由 DrawingPopupHandler 单独承载；以下透明限制只针对普通原生控件的 ToolStrip 路径。
///
/// <para>
/// <b>为什么选 <c>ToolStripDropDown</c></b>：它是 WinForms 的<b>一等浮层原语</b>，
/// 自带"无标题栏、可越出窗口边界、可承载任意 <see cref="Control"/>、自带点击外部关闭"。
/// 这些恰好是 <see cref="IPopup"/> 契约里最贵的几条，套到原生原语上几乎是免费的。
/// 替代方案 <c>Form</c> + <c>TopMost = true</c> 行得通但要自己处理"点外部关闭"与
/// "无标题栏 / 无任务栏入口"，所有这些都是 <c>ToolStripDropDown</c> 已经做好的事。
/// </para>
///
/// <para>
/// <b>承载任意 Control</b>：<c>ToolStripDropDown.Items</c> 只收 <c>ToolStripItem</c>，
/// 不能直接塞 <c>Control</c>。标准做法是用 <see cref="ToolStripControlHost"/> 把
/// <c>Control</c> 包成 <c>ToolStripItem</c>，这是 WinForms 文档与社区一致推荐的路。
/// 所以本桥在 <see cref="MapChild"/> 里做的事就是：把虚拟子视图的原生
/// <see cref="Control"/> 装进 <c>ToolStripControlHost</c>，再挂进 <c>Items</c>。
/// </para>
///
/// <para>
/// <b>方向控制</b>：<see cref="ToolStripDropDown"/> 没有公开的 <c>Direction</c> 属性
/// （那是 <c>ToolStripDropDownButton.DropDownDirection</c> 上的事，是"宿主按钮"的属性）。
/// 这里走的是 <c>Show(Control, Point, ToolStripDropDownDirection)</c> 这个三参重载，
/// 它是 <c>ToolStripDropDown</c> 唯一公开的、能从外部强制方向的重载。
/// </para>
///
/// <para>
/// <b>越界</b>：<c>ToolStripDropDown</c> 默认就不在窗口客户区内（它是 OS 级顶层弹层），
/// 所以"浮层要能越出宿主窗口边界"这条契约 <b>天然满足</b>，不用特别开开关。
/// </para>
///
/// <para>
/// <b>本平台对契约的兑现程度</b>：
/// <list type="bullet">
/// <item>四条边（Bottom / Top / Left / Right）→ <see cref="ToolStripDropDownDirection"/>
///   四档，<b>完全支持</b>。</item>
/// <item><see cref="PopupPlacement.Center"/> / <see cref="PopupPlacement.Relative"/>
///   → 降级为 <see cref="PopupPlacement.Bottom"/>：本平台没有"居中"或"覆盖"这两档
///   的摆位语义（与 GTK / GTK4 / WinUI 同源）。</item>
/// <item><see cref="IPopup.StaysOpen"/> = <c>true</c> → 关掉
///   <see cref="ToolStripDropDown.Closing"/> 上的轻量关闭闸门
///   （<see cref="ToolStripDropDownCloseReason.ItemClicked"/> /
///   <see cref="ToolStripDropDownCloseReason.AppFocusChange"/> /
///   <see cref="ToolStripDropDownCloseReason.AppClicked"/> / <see cref="ToolStripDropDownCloseReason.Keyboard"/>），
///   只允许程序显式 <see cref="ToolStripDropDown.Close()"/>。
///   <b>完全支持</b>。</item>
/// <item><see cref="IPopup.HasArrow"/> → <b>本平台不读</b>：<c>ToolStripDropDown</c>
///   没有"指向锚点的箭头"概念，按契约"缺键不映射"静默忽略。</item>
/// <item><see cref="IPopup.FlipOnOverflow"/> → <b>本平台不读</b>：WinForms 放不下时
///   按 <see cref="ToolStripDropDownDirection"/> 自身的规则挪动，没有可关的开关。</item>
/// <item>透明背景 → <b>默认降级</b>：浮层是 OS 级顶层窗口，"表面透明而内容保留"的
///   逐像素透明做不到（与 WindowHandler 的 <c>Backdrop=Transparent</c> 那条 2026-09
///   决策同源）。唯一出路是有损的色键，框架不擅自启用 —— 需要"背景透明"时由用户
///   显式调 <see cref="PopupExtensions.SetTransparencyKey"/>（损失边界见其文档）。
///   默认的 <c>Background = 透明</c> 只是"内容根不画填充"，浮层灰底照旧。</item>
/// </list>
/// </para>
/// </summary>
public class PopupHandler : ViewHandler<IPopup, PlatformView<ToolStripDropDown>>, IPopupHandler, IBackgroundSetter, IMessageFilter
{
    // ToolStripDropDown 的 Closed 订阅。存成字段是为了 Disconnect 时能精确摘掉 ——
    // WinForms 的事件委托按值去重是看 instance.method 组合，lambda 每次 new 一个
    // 摘不掉，会留下悬挂回调（窗口关了还在回调 Core）。
    ToolStripDropDownClosedEventHandler? _onClosed;
    private bool _keyboardFilterActive;
    private void StopKeyboardFilter()
    {
        if (!_keyboardFilterActive) return;
        _keyboardFilterActive = false;
        System.Windows.Forms.Application.RemoveMessageFilter(this);
    }

    // "保持打开"闸门：跟踪 StaysOpenGuard 当前是否挂在 Closing 上，
    // 避免每次 Open 时无脑 += 造成重复订阅 —— .NET 的 Closing 是 multicast 的，
    // 同一 lambda 订阅两次会被触发两次，e.Cancel = true 还是管用，但很丑；
    // 用更细的"按值去重"代替按 instance.method 去重。
    // ⚠️ 标注 internal 而不是 private —— 它需要被静态的 MapOpen 读到
    // （map 是接 handler 实例方法派发的，handler 自己的字段它能看）。
    internal bool _staysOpenGuardActive;

    // —— 色键透明通道（opt-in，见 PopupExtensions.SetTransparencyKey）——
    // 键色与"开色键之前的 renderer / 阴影"都要留底：Clear 时恢复。handler 会被复用，
    // Disconnect 时必须清干净，否则上一个视图的底色状态会带进下一个视图。
    internal WinFormsColor? _transparencyKey;
    ToolStripRenderer? _rendererBeforeKey;
    bool? _dropShadowBeforeKey;

    // 句柄重建会丢扩展样式（改 DropShadowEnabled 的类样式就会触发重建），分层样式 +
    // 色键属性必须在 HandleCreated 上补挂。委托存字段与 _onClosed 同一条理由：
    // 事件订阅按值去重靠不住，lambda 每次 new 一个摘不掉。
    EventHandler? _onHandleCreated;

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
    };

    protected override PlatformView<ToolStripDropDown> CreatePlatformElement()
    {
        var dropdown = new ToolStripDropDown
        {
            // 浮层不该出现在任务栏里 —— 它是临时内容层，不该让用户把它"最小化"或
            // 通过任务栏恢复（那样会脱离原浮层应有的生命周期）。ToolStripDropDown
            // 默认就不在任务栏（TopLevel = true 但 OwnerItem = null），
            // 这里只是显式声明意图，避免后人改默认时把它带进任务栏。
        };
        // ⚠️ 这里只创建容器，**不要**往 Items 里塞占位项 —— MapChild 会按需挂
        // 真实的子控件；提前塞项会让"还没设 Child 就被打开"的情况下冒出空 ToolStripItem。
        return new PlatformView<ToolStripDropDown>(dropdown, dropdown.Handle, dropdown.Dispose);
    }

    protected override void ConnectHandler(IPopup virtualView, PlatformView<ToolStripDropDown> platformView)
    {
        // 关闭必须回报给 Core —— 否则 IPopup.IsOpen 一直停在 true，
        // 下一次 Open() 被"幂等"挡住，浮层从此再也打不开。
        // 这条同时覆盖"用户点外部 / Esc / 宿主失焦"与"代码显式 Close"两条路径：
        // 两条路径最终都走到 ToolStripDropDown.Closed，我们只挂这一个事件就够了。
        // ⚠️ `PlatformView<T>.View` 声明为 `T?`（`base.View as T`），解引用前必须守卫 ——
        // 本仓八个桥一律写 `if (platformView.View is { } x)`，直接 `.View.` 在 Debug 下是 CS8602 错误。
        if (platformView.View is not { } dropdown) return;

        _onClosed = (_, _) => { StopKeyboardFilter(); virtualView.OnClosed(EventArgs.Empty); };
        dropdown.Closed += _onClosed;
        dropdown.LocationChanged += PlacementChanged;
        dropdown.SizeChanged += PlacementChanged;
    }

    protected override void DisconnectHandler(IPopup virtualView, PlatformView<ToolStripDropDown> platformView)
    {
        // 先摘字段、再解引用原生控件：即使此刻取不到控件，委托字段也必须清掉 ——
        // 否则 handler 被复用到下一个视图时还挂着上一轮的 lambda（浮层关了还在回调 Core）。
        StopKeyboardFilter();
        var onClosed = _onClosed;
        _onClosed = null;

        // StaysOpenGuard 状态一并清：handler 会被复用，归属变了 flag 不能留。
        _staysOpenGuardActive = false;

        // 色键通道一并清：先留底再归零字段（即使取不到控件，状态也必须清 ——
        // 与 _onClosed 同一条"复用不带旧状态"），renderer/阴影等拿到控件后再恢复。
        var onHandleCreated = _onHandleCreated;
        _onHandleCreated = null;
        var rendererBeforeKey = _rendererBeforeKey;
        var dropShadowBeforeKey = _dropShadowBeforeKey;
        _transparencyKey = null;
        _rendererBeforeKey = null;
        _dropShadowBeforeKey = null;

        if (platformView.View is not { } dropdown) return;

        if (onClosed is not null) dropdown.Closed -= onClosed;
        dropdown.LocationChanged -= PlacementChanged;
        dropdown.SizeChanged -= PlacementChanged;
        if (onHandleCreated is not null) dropdown.HandleCreated -= onHandleCreated;
        if (rendererBeforeKey is not null)
        {
            dropdown.Renderer = rendererBeforeKey;
            if (dropShadowBeforeKey is { } shadow) dropdown.DropShadowEnabled = shadow;
        }

        // 摘钩后再收起，避免原生控件在销毁过程中还触发 Closed → 误回报 Core。
        dropdown.Close();
    }

    private void PlacementChanged(object? sender, EventArgs e) => ReportPlacement();
    private void ReportPlacement()
    {
        if (VirtualView is not IPopup { IsOpen:true } view || view is not IPopupPlacementFeedback ||
            GetDropdown(this) is not { Visible:true } || GetControl(view.Child?.Handler) is not { IsHandleCreated:true } child ||
            GetControl(view.PlacementTarget?.Handler) is not { IsHandleCreated:true } anchor) return;
        var origin=anchor.PointToClient(child.PointToScreen(System.Drawing.Point.Empty));
        PopupPlacementFeedback.Report(view,new Rect(Dpi.ToLogical(anchor,origin.X),Dpi.ToLogical(anchor,origin.Y),
            Dpi.ToLogical(anchor,child.ClientSize.Width),Dpi.ToLogical(anchor,child.ClientSize.Height)));
    }

    public bool PreFilterMessage(ref Message message)
        => VirtualView is { } popup && PlatformView?.View is { IsDisposed:false } native && RouteKeyboard(ref message,popup,native);
    internal static bool RouteKeyboard(ref Message message,IPopup popup,Control native)
    {
        var down = message.Msg is 0x0100 or 0x0104;
        if (!down && message.Msg is not (0x0101 or 0x0105)) return false;
        if (!popup.IsOpen ||
            Control.FromHandle(message.HWnd) is not { } target || !ReferenceEquals(target.TopLevelControl,native)) return false;
        var key = KeyMap.ToKey((int)message.WParam);
        if (key == MicroSugar.Mxui.Input.Key.None) return false;
        var keys = Control.ModifierKeys;
        var modifiers = ((keys & Keys.Control) != 0 ? MicroSugar.Mxui.Input.ModifierKeys.Ctrl : 0) |
            ((keys & Keys.Shift) != 0 ? MicroSugar.Mxui.Input.ModifierKeys.Shift : 0) |
            ((keys & Keys.Alt) != 0 ? MicroSugar.Mxui.Input.ModifierKeys.Alt : 0);
        var args = new KeyEventArgs(key,modifiers,down && ((long)message.LParam & (1L<<30)) != 0);
        if (popup.Child is IView child)
        { if (down) child.OnKeyDown(args); else child.OnKeyUp(args); }
        return args.Handled;
    }

    static ToolStripDropDown? GetDropdown(IPopupHandler? handler) => handler?.PlatformView?.View;

    static Control? GetControl(IViewHandler? handler) => handler?.PlatformView?.View as Control;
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
    void IBackgroundSetter.SetBackground(MicroSugar.Mxui.Media.Brush? brush)
        => ApplyContentBackground(VirtualView as IPopup);

    static void ApplyContentBackground(IPopup? view)
    {
        if (view is null) return;
        if (view.Child?.Handler is IBackgroundSetter setter) setter.SetBackground(view.Background);
    }

    // —— 色键透明（opt-in，2026-09-18）——
    //
    // 这是"背景透明而内容保留"在本平台唯一的兑现机制，且是**有损**的（色键抠洞），
    // 所以框架不擅自启用 —— 与 WindowHandler 的 Backdrop=Transparent 那条 2026-09
    // 决策同一立场：默认降级，需要时由用户显式 opt-in（PopupExtensions.SetTransparencyKey）。
    //
    // 机制三层：
    //   1. 渲染器：浮层自己的表面（底色/边框/图像边距）全部画成键色 —— 这些像素随即
    //      被 DWM 抠成透明。内容根是独立的子窗口 HWND（ToolStripControlHost 承载），
    //      不经过这个渲染器，内容像素天然不受影响 —— 除非内容自己也用了键色（有损即此）。
    //      内容根的"透明 BackColor"靠 WinForms 的模拟透明借父底：借到的正是键色，
    //      于是透明区域无缝地整体被抠掉，内容不需要知道键色是什么。
    //   2. 分层样式 + 色键属性：WS_EX_LAYERED + SetLayeredWindowAttributes(LWA_COLOR_KEY)。
    //      句柄重建会丢扩展样式，HandleCreated 上补挂（见 _onHandleCreated 字段注释）。
    //   3. 关阴影：CS_DROPSHADOW 的影子跟窗口矩形走 —— 透明后会在看不见的区域
    //      外仍画一圈矩形影子，必须关（Clear 时恢复）。
    internal void SetTransparencyKey(WinFormsColor? key)
    {
        if (PlatformView?.View is not { } dropdown) return;

        if (key is null)
        {
            ClearTransparencyKey(dropdown);
            return;
        }

        _transparencyKey = key;
        if (_rendererBeforeKey is null)
        {
            _rendererBeforeKey = dropdown.Renderer;
            _dropShadowBeforeKey = dropdown.DropShadowEnabled;
            dropdown.DropShadowEnabled = false;   // 见上第 3 条
        }
        dropdown.Renderer = new KeyedPopupRenderer(key.Value);

        HookHandleCreated(dropdown);
        if (dropdown.IsHandleCreated) ApplyLayeredKey(dropdown, key.Value);
    }

    void ClearTransparencyKey(ToolStripDropDown dropdown)
    {
        if (_onHandleCreated is not null)
        {
            dropdown.HandleCreated -= _onHandleCreated;
            _onHandleCreated = null;
        }
        if (_rendererBeforeKey is not null)
        {
            dropdown.Renderer = _rendererBeforeKey;
            if (_dropShadowBeforeKey is { } shadow) dropdown.DropShadowEnabled = shadow;
            _rendererBeforeKey = null;
            _dropShadowBeforeKey = null;
        }
        _transparencyKey = null;

        if (!dropdown.IsHandleCreated) return;
        // 撤分层样式即撤色键 —— 与 WinForms 自家"Opacity 写回 1.0 时撤 WS_EX_LAYERED"
        // 同一条惯例。若用户同时用了 Opacity<1，这里会把整窗半透明一并撤掉：
        // 两个 opt-in 同用本就罕见，重新设一次 Opacity 即可（扩展文档已写明）。
        var h = dropdown.Handle;
        var ex = User32Interop.GetWindowLongPtr(h, User32Interop.GWL_EXSTYLE);
        User32Interop.SetWindowLongPtr(h, User32Interop.GWL_EXSTYLE, ex & ~(nint)User32Interop.WS_EX_LAYERED);
        User32Interop.RefreshFrame(h);
    }

    void HookHandleCreated(ToolStripDropDown dropdown)
    {
        if (_onHandleCreated is not null) return;
        _onHandleCreated = (_, _) =>
        {
            // 句柄重建后扩展样式归零，分层样式 + 色键属性补挂（renderer 是 Control
            // 属性，不随句柄重建丢失，无需重设）。
            if (_transparencyKey is { } key && PlatformView?.View is { } dd && dd.IsHandleCreated)
                ApplyLayeredKey(dd, key);
        };
        dropdown.HandleCreated += _onHandleCreated;
    }

    static void ApplyLayeredKey(ToolStripDropDown dropdown, WinFormsColor key)
    {
        var h = dropdown.Handle;
        var ex = User32Interop.GetWindowLongPtr(h, User32Interop.GWL_EXSTYLE);
        if ((ex & (nint)User32Interop.WS_EX_LAYERED) == 0)
            User32Interop.SetWindowLongPtr(h, User32Interop.GWL_EXSTYLE, ex | User32Interop.WS_EX_LAYERED);
        // COLORREF = 0x00BBGGRR；Color.ToArgb() = AARRGGBB，字节序相反。alpha 位被
        // 忽略（色键只认 RGB：键色像素是"全透明 + 点击穿透"，不是半透明）。
        var colorref = key.R | (key.G << 8) | (key.B << 16);
        User32Interop.SetLayeredWindowAttributes(h, colorref, 0, User32Interop.LWA_COLOR_KEY);
    }

    /// <summary>
    /// 色键模式的渲染器：把浮层自己的表面（底色、边框、图像边距）全部画成键色。
    /// 项级的悬停高亮等不动 —— 内容自身的外观归内容。
    /// </summary>
    sealed class KeyedPopupRenderer : ToolStripProfessionalRenderer
    {
        readonly WinFormsColor _key;
        public KeyedPopupRenderer(WinFormsColor key) => _key = key;

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(_key);
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) => e.Graphics.Clear(_key);
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) => e.Graphics.Clear(_key);
    }

    /// <summary>
    /// 把浮层内容挂进原生 <see cref="ToolStripDropDown"/>。
    ///
    /// <para>
    /// <b>WinForms 的形状</b>：<c>ToolStripDropDown.Items</c> 只收
    /// <see cref="ToolStripItem"/>。要把任意 <see cref="Control"/> 装进去，需要先用
    /// <see cref="ToolStripControlHost"/> 包一层 —— 这是 WinForms 文档与社区一致推荐的路。
    /// </para>
    /// </summary>
    static void MapChild(IPopupHandler handler, IPopup view)
    {
        if (GetDropdown(handler) is not { } dropdown) return;
        if (GetControl(view.Child?.Handler) is not { } content) return;

        // ToolStripDropDown 一次只承载一个 Control：旧的 Host（如果有）摘掉再换新。
        // 这一步无值相等的捷径可走 —— ToolStripControlHost 是个 wrapper，不是引用相等的 Control。
        if (dropdown.Items.Count == 1 && dropdown.Items[0] is ToolStripControlHost oldHost
            && ReferenceEquals(oldHost.Control, content))
            return;

        dropdown.Items.Clear();
        dropdown.Items.Add(new ToolStripControlHost(content));

        // 内容换了（或首次挂上），把浮层的背景补交给新的内容根。
        // 必须补这一下：Background 可能**早于** Child 被设（全局 ViewMapper 的键
        // 排在 PopupMapper 自己的键之前），那一刻内容根还不存在，值会被丢掉。
        ApplyContentBackground(view);
    }

    static void MapOpen(IPopupHandler handler, IPopup view, object? args)
    {
        if (GetDropdown(handler) is not { } dropdown) return;

        // Without an anchor, leave the popup closed. Only OnOpened acknowledges success.
        if (GetControl(view.PlacementTarget?.Handler) is not { } anchor) return;

        // 见类型注释：把契约的 Placement 翻成 ToolStripDropDownDirection。
        // 方向走 Show 的三参重载 —— ToolStripDropDown 的方向控制就这么一条公开入口。
        var direction = ToDirection(view.Placement);

        // StaysOpen = true 时挂上闸门；false 时如果之前挂着就摘掉。
        // 用 _staysOpenGuardActive 防止同一 handler 实例被复用时重复订阅：
        // .NET 的事件订阅不按值去重（同一个 method 挂两次也会被调用两次），
        // flag 才是这条通道的"权威身份"。
        // 强转为具体类：_staysOpenGuardActive 是 IPopupHandler 接口里没有的实例字段，
        // 静态 mapper 拿到的是接口引用 —— 走具体类型才能看到它（与 GTK3 的 _onClosed 同源）。
        var self = (PopupHandler)handler;
        // Drawing popups own their focus family and dismissal. ToolStrip menu mode
        // would independently filter their input and parent/child activation.
        dropdown.AutoClose = view is not MicroSugar.Mxui.DrawControls.IDrawingPopupInputPolicy;
        if (view.StaysOpen)
        {
            if (!self._staysOpenGuardActive)
            {
                dropdown.Closing += StaysOpenGuard;
                self._staysOpenGuardActive = true;
            }
        }
        else if (self._staysOpenGuardActive)
        {
            dropdown.Closing -= StaysOpenGuard;
            self._staysOpenGuardActive = false;
        }

        // 偏移：Dpi 把虚拟像素换算到物理像素 —— 跟 ButtonHandler 的 MapSetFrame 同源。
        // ToolStripDropDownDirection 已经把"哪条边"算进去了，剩下的是像素级挪动。
        int x = Dpi.ToDevice(anchor, view.HorizontalOffset);
        int y = Dpi.ToDevice(anchor, view.VerticalOffset);

        // Show 的三参重载：相对锚点控件、按方向摆放、再叠加 (x, y) 偏移。
        if (view is IPopupAnchorBounds { AnchorBounds: Rect bounds })
        {
            var point = PopupAnchorPlacement.Place(bounds,new Size(view.Width,view.Height),view.Placement,view.HorizontalOffset,view.VerticalOffset);
            dropdown.Padding = Padding.Empty;
            if (dropdown.Items.Count == 1) dropdown.Items[0].Margin = Padding.Empty;
            var pixel = new System.Drawing.Point(Dpi.ToDevice(anchor,point.X),Dpi.ToDevice(anchor,point.Y));
            // Reposition/protect a parent without reentering ToolStrip's modal menu mode.
            if (dropdown.Visible) dropdown.Location = anchor.PointToScreen(pixel);
            else dropdown.Show(anchor,pixel,ToolStripDropDownDirection.BelowRight);
        }
        else dropdown.Show(anchor, new System.Drawing.Point(x, y), direction);

        view.OnOpened(EventArgs.Empty);
        self.ReportPlacement();
        if (dropdown.Visible && handler is PopupHandler popupHandler && !popupHandler._keyboardFilterActive)
        {
            popupHandler._keyboardFilterActive = true;
            System.Windows.Forms.Application.AddMessageFilter(popupHandler);
        }
    }

    static void MapClose(IPopupHandler handler, IPopup view, object? args)
    {
        // Close 会触发 Closed → 回到 OnClosed，Core 的状态由那条路径清。
        // 这里不再手动调一次，避免 Closed 事件被发两遍。
        GetDropdown(handler)?.Close();
    }

    static void MapIsPopupSupported(IPopupHandler handler, IPopup view, object? args)
    {
        if (args is not PopupSupportRequest request) return;
        request.TrySetResult(true);
    }

    /// <summary>
    /// "保持打开"闸门：把用户点外部 / 失焦 / 点子项 / Esc 这几条路径吃掉，
    /// 让 <see cref="ToolStripDropDown"/> 只听从代码的 <see cref="ToolStripDropDown.Close()"/>。
    /// 必须挂在 <see cref="ToolStripDropDown.Closing"/> 上 —— <c>Closed</c> 是已关之后才发，
    /// 那时再 Cancel 已经晚了。
    /// </summary>
    static void StaysOpenGuard(object? sender, ToolStripDropDownClosingEventArgs e)
    {
        // 见 ToolStripDropDownCloseReason 文档 —— 5 档里只放行"显式 Close"那条。
        if (e.CloseReason == ToolStripDropDownCloseReason.CloseCalled) return;
        e.Cancel = true;
    }

    /// <summary>
    /// 把契约的 <see cref="PopupPlacement"/> 翻译成 <see cref="ToolStripDropDownDirection"/>。
    /// 降级策略见类型注释：<see cref="PopupPlacement.Center"/> /
    /// <see cref="PopupPlacement.Relative"/> 没有对应物，落 <c>BelowLeft</c>
    /// （=底部方向，与两个 GTK 桥 / WinUI 的 "Relative → Bottom" 同源）。
    /// </summary>
    static ToolStripDropDownDirection ToDirection(PopupPlacement placement) => placement switch
    {
        PopupPlacement.Top => ToolStripDropDownDirection.AboveRight,
        PopupPlacement.Left => ToolStripDropDownDirection.Left,
        PopupPlacement.Right => ToolStripDropDownDirection.Right,
        // Bottom / Center / Relative —— 见类型注释的降级说明。
        _ => ToolStripDropDownDirection.BelowLeft,
    };
}
