namespace MicroSugar.Mxui;

/// <summary>
/// 浮层：挂在某个锚点旁边、<b>不参与宿主窗口布局</b>的临时内容层。
/// 下拉菜单、上下文菜单、Tooltip、Flyout 都归这一类。
///
/// <para>
/// <b>为什么不是 <see cref="IWindow"/></b>（本设计最关键的一条）：
/// 浮层"有平台呈现"这件事和窗口很像，但它<b>不是一个顶层应用窗口</b> ——
/// 它不该出现在 <see cref="IWindowManager.All"/> 里，也不该参与
/// <see cref="AppExitMode.OnLastWindowClosed"/> 或
/// <see cref="AppExitMode.OnMainWindowClosed"/> 的判定。
///
/// 若让它实现 <see cref="IWindow"/>，<c>Show()</c> 里的自动登记会把它塞进登记册，
/// 于是"屏幕上还挂着一个 tooltip"就足以让"窗口都关了"永远不成立 ——
/// 应用从此不肯自己退出，而且这个 bug 极难定位（表现是"关了所有窗口但进程不退"，
/// 谁也不会想到是一个浮层没关）。所以本接口只继承 <see cref="IVirtualView"/>，
/// 与登记册彻底无关。
/// </para>
///
/// <para>
/// <b>为什么不进视觉树</b>：<see cref="IView"/> 的 Measure / Arrange 是由父面板
/// 驱动的，而浮层的尺寸与位置都跟父容器无关 —— 它要能越出宿主窗口边界
/// （这是浮层区别于"画在窗口里的一个元素"的根本点）。
/// 所以它的内容由自己测量，位置由平台算，见 <see cref="PopupPlacement"/> 的说明。
/// </para>
///
/// <para>
/// <b>轻量关闭（light dismiss）</b>：<see cref="StaysOpen"/> 为 <c>false</c>（默认）时，
/// 点击浮层之外、按 Esc、或宿主窗口失焦都会让它关闭。这是各平台原生浮层的固有行为，
/// 本框架把它收成同一个开关。需要"必须由代码显式关闭"的浮层（例如带表单的对话框）
/// 请设 <see cref="StaysOpen"/> = <c>true</c>。
/// </para>
///
/// <para>
/// <b>能力边界与降级</b>：本框架把浮层映射到各平台的<b>原生浮层原语</b>
/// （WinUI 的 <c>Popup</c>、GTK3/GTK4 的 <c>Gtk.Popover</c>、macOS 的
/// <c>NSPopover</c>、Android 的 <c>PopupWindow</c>、iOS 的
/// <c>UIPopoverPresentationController</c>、Wasm 的绝对定位元素、
/// WinForms 的 <c>ToolStripDropDown</c>）。
/// 平台没有可用原语时按本框架惯例<b>缺键不映射</b>：
/// <see cref="IsPopupSupported"/> 返回 <c>false</c>，<see cref="Open"/> 静默无效果，
/// <b>绝不抛异常</b> —— 与 <see cref="IWindow.IsTitleBarCustomSupported"/> 同一姿态。
/// </para>
///
/// <para>
/// <b>背景落在内容根上（八平台共性，2026-09-18 补）</b>：原生浮层<b>没有"自己的表面"</b>
/// —— 它不进视觉树、本体不画任何东西，背景一律由<b>内容</b>承担
/// （WinUI 的原生 <c>Popup</c> 甚至是 <c>FrameworkElement</c> 而不是 <c>Control</c>，
/// 连 <c>Background</c> 属性都不存在）。所以继承自 <see cref="IView"/> 的
/// <see cref="IView.Background"/> 在浮层上被桥接层<b>转交给浮层内容根</b>绘制，
/// 语义与 <see cref="IWindow"/> 的 <c>Background</c>（同样画在内容根上）一致。
/// </para>
///
/// <para>
/// 推论：<b>浮层内容根自己的 <c>Background</c> 与浮层的 <c>Background</c> 是同一个出口</b>
/// （后设的压过先设的），二者不要同时用；内容根不是容器时静默不生效，不抛异常。
/// </para>
///
/// <para>
/// <b>背景材质（半透明）不在本契约里</b>：能"在内容之下铺一层合成器材质"的平台只是子集，
/// 故按能力接口处置 —— 见 <see cref="IPopupBackdropSetter"/>。注意这给到的是
/// <b>半透明材质</b>，不是"透出桌面"的真透明（浮层要能越界，就会被平台放进自己的顶层窗口，
/// 而顶层窗口的逐像素透明在多数平台上做不到）。
/// </para>
///
/// <para>
/// <b>宿主描边的显隐同样不在本契约里</b>：部分平台的原生浮层会自己画一圈描边
/// （GTK3 / GTK4 的 <c>Gtk.Popover</c>），另一些什么都不画 ——
/// 要"去掉宿主那圈线"以拉齐各平台观感时用 <see cref="IPopupBorderSetter"/>。
/// 它<b>不</b>干预内容根自己画的 <c>Border</c>。
/// </para>
/// </summary>
public interface IPopup : IView, IVirtualView
{
    /// <summary>
    /// 浮层承载的内容。由浮层自己 Measure / Arrange（不走父面板的布局）。
    /// 浮层的尺寸默认由它决定（自适应内容），除非显式设了
    /// <see cref="IView.Width"/> / <see cref="IView.Height"/>。
    /// </summary>
    IVirtualView? Child { get; set; }

    /// <summary>
    /// 锚点：浮层相对谁摆放。必须是<b>已经上屏</b>的视图
    /// （还没显示过的视图没有屏幕矩形，平台无处可放）。
    /// 为 <c>null</c> 时由桥接层自行决定（通常退化为屏幕或窗口中心）。
    /// </summary>
    IVirtualView? PlacementTarget { get; set; }

    /// <summary>期望的放置方向。是"意图"不是"保证"，见 <see cref="PopupPlacement"/>。</summary>
    PopupPlacement Placement { get; set; }

    /// <summary>在放置方向算出的位置上再横向偏移多少（逻辑像素）。允许负值。</summary>
    double HorizontalOffset { get; set; }

    /// <summary>在放置方向算出的位置上再纵向偏移多少（逻辑像素）。允许负值。</summary>
    double VerticalOffset { get; set; }

    /// <summary>
    /// 平台是否应该在浮层与锚点之间画一个指向箭头（若该平台的原语支持）。
    /// 这是<b>观感提示</b>不是几何保证，静默忽略，不抛异常。
    ///
    /// <para>
    /// ⚠️ <b>只有 2/8 个桥读它</b>（2026-09-18 审计）：GTK4（<c>SetHasArrow</c>）与 iOS
    /// （借 <c>PermittedArrowDirections</c>，且 Apple 未把"用 <c>Unknown</c> 去掉箭头"
    /// 写成正式约定）。其余六桥都<b>不读</b>，但原因分两种：
    /// <list type="bullet">
    /// <item><b>原语根本没有箭头概念</b> —— WinUI / WinForms / Wasm / Android：
    /// 要画只能自己往内容上画。</item>
    /// <item><b>箭头是原生外观的固有组成部分，没有公开开关</b> —— macOS（<c>NSPopover</c>）、
    /// GTK3（箭头由<b>主题</b>决定）。这两种情形下 <c>false</c> <b>表达不出来</b>，
    /// 不是"漏了"。</item>
    /// </list>
    /// </para>
    /// </summary>
    bool HasArrow { get; set; }

    /// <summary>
    /// <c>true</c> = 不自动关闭，只能由代码显式 <see cref="Close"/>。
    /// 默认 <c>false</c> = 轻量关闭（点击外部 / Esc / 宿主失焦都关）。
    /// </summary>
    bool StaysOpen { get; set; }

    /// <summary>
    /// <c>true</c>（默认）时，期望位置放不下会自动翻到对侧（下方放不下就翻上方）。
    ///
    /// <para>
    /// <b>设 <c>false</c> 不是每个平台都有效</b>：自己计算弹层坐标的平台（Android、Wasm、鸿蒙，
    /// 以及 WinUI 使用显式锚点时）遵守它；由系统原生弹层决定位置的平台（WinForms、GTK3、GTK4、
    /// iOS、macOS，以及 WinUI 使用普通锚点时）总是按系统的规则翻转，没有公开的开关。
    /// </para>
    /// </summary>
    bool FlipOnOverflow { get; set; }

    /// <summary>
    /// 当前是否处于打开状态。
    ///
    /// <para>
    /// <b>它由平台的回执来同步，而不是由 <see cref="Open"/> / <see cref="Close"/> 直接改写</b>：
    /// 打开时由平台回报 <see cref="OnOpened"/> 置为 <c>true</c>；
    /// 关闭时一律由平台回报 <see cref="OnClosed"/> 置回 <c>false</c>。
    /// 所以"命令下出去了"不等于"状态已经改了"—— 这正是它不会说谎的原因。
    /// </para>
    /// </summary>
    bool IsOpen { get; }

    /// <summary>已打开。由桥接层在原生浮层真正显示出来后触发。</summary>
    event EventHandler? Opened;

    /// <summary>已关闭。无论是用户轻量关闭、Esc、还是代码调用 <see cref="Close"/>，都会触发。</summary>
    event EventHandler? Closed;

    /// <summary>打开浮层。不支持浮层的平台上静默无效果（见类型注释）。</summary>
    void Open();

    /// <summary>
    /// 关闭浮层。未打开时调用无效果。
    ///
    /// <para>
    /// <b>本方法只把关闭命令下给平台，自己不碰 <see cref="IsOpen"/>、也不触发
    /// <see cref="Closed"/></b> —— 那两件事都发生在平台回报 <see cref="OnClosed"/> 时
    /// （与 <c>Window.Close()</c> / <c>Window.OnClosed</c> 同一分工）。
    /// 于是若平台把这次关闭取消了（如 <c>WinForms</c> 的 <c>FormClosing</c> 里
    /// <c>e.Cancel = true</c>），<see cref="IsOpen"/> 会诚实地留在 <c>true</c>，
    /// 再调一次本方法即可重试。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不能在这里先把 <see cref="IsOpen"/> 清成 <c>false</c></b>：
    /// 那会把平台迟到的回执挡在 <see cref="OnClosed"/> 的幂等守卫之外
    /// （回执到达时状态已经是"已关闭"，守卫直接返回）——
    /// 结果是"代码调用 <see cref="Close"/> 时 <see cref="Closed"/> 永不触发"，
    /// 而 <see cref="Closed"/> 的文档明确承诺过这条路径也会触发。
    /// </para>
    /// </summary>
    void Close();

    // —— 事件触发方法（由桥接层在原生事件发生时调用）——

    /// <summary>桥接层回报"浮层真的显示出来了"。</summary>
    void OnOpened(EventArgs e);

    /// <summary>
    /// 桥接层回报"浮层已关闭"。<b>轻量关闭也必须走这里</b> ——
    /// 否则 <see cref="IsOpen"/> 会一直停在 <c>true</c>，浮层再也打不开。
    /// </summary>
    void OnClosed(EventArgs e);

    /// <summary>
    /// 查询当前运行环境（OS + 平台 Bridge）是否支持浮层。
    /// 不支持时 <see cref="Open"/> 静默无效果（缺键 → 不映射），不抛异常。
    /// </summary>
    bool IsPopupSupported();
}
