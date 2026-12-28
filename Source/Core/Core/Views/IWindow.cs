using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui;

public interface IWindow : IView, IVirtualView, IPlatformInitialized
{
    // —— 已有 ——
    double X { get; set; }
    double Y { get; set; }

    string? Title { get; set; }
    IVirtualView? Content { get; set; }

    float GetDisplayDensity();

    // —— 屏幕 ——
    // ⚠️ 这里**只有一条**，不是遗漏 —— 这是刻意的归属划分：
    //    屏幕枚举 / 点查询 / 变化通知都是**操作系统自身的能力**，
    //    与有没有窗口、有几个窗口毫不相干，所以它们挂在**应用**上
    //    （MxuiApplication.SharedApplication.Displays → IDisplayProvider 的
    //    GetAllDisplays / FromPoint / Changed）。
    //    跟窗口有关的只有"**这个**窗口在哪块屏上"，也就是下面这一条。
    //    别把那些搬回窗口：那意味着"这台机器有几块屏"必须先造一个窗口才能问。
    //
    // 完整语义、单位约定与"工作区拿不到"的判据见 Display 的类型注释。

    /// <summary>
    /// 取本窗口当前所在的那块屏；平台报不出时返回 <c>null</c>。
    ///
    /// <para>
    /// 用平台"按窗口找屏"的原生入口（比"枚举全部再用矩形求交"准 ——
    /// 窗口跨屏时求交没有确定答案）。窗口尚未显示时给的是"窗口被创建时所在的屏"
    /// （本机实测：未 <c>Show()</c> 的窗口返回主屏），不保证与显示后一致。
    /// </para>
    ///
    /// <para>
    /// 只想问"这块屏多大 / 缩放多少"时<b>不要</b>用这里绕 —— 那跟窗口无关，
    /// 用 <see cref="IMxuiApplication.Displays"/> 上的 <see cref="IDisplayProvider.GetAllDisplays"/>。只有"<b>这个窗口</b>的缩放"才需要窗口，
    /// 而那本来就是 <see cref="GetDisplayDensity"/>。
    /// </para>
    ///
    /// <para>
    /// <b>降级</b>：Handler 为 <c>null</c>、或本平台桥接层没注册这个键时返回 <c>null</c>
    /// （不是抛异常）。这与 <see cref="IsBackdropSupported"/> 的兜底方向相反、
    /// 与 <see cref="IsTitleBarCustomSupported"/> 一致。
    /// </para>
    /// </summary>
    Display? GetCurrentDisplay();

    /// <summary>
    /// 本窗口<b>所在的那块屏换了</b>时触发（跨屏拖动、或系统把窗口挪到别的屏上）。
    ///
    /// <para>
    /// <b>为什么需要它</b>：<see cref="GetCurrentDisplay"/> 是个"随时可问的当前值"，
    /// 但"值变了"这件事以前没有任何信号 —— <see cref="LocationChanged"/> 只告诉你
    /// "窗口动了"（拖拽中会连续报很多次），而 <see cref="IDisplayProvider.Changed"/>
    /// 说的是<b>显示器配置</b>变了、与窗口在哪块屏无关。
    /// 于是应用只能自己去猜"这次移动有没有换屏"，还得自己缓存上一块屏的 Id 去重 ——
    /// 那是框架该收口的活。
    /// </para>
    ///
    /// <para>
    /// <b>只在"真的换屏"时报</b>：同一个屏内移动、以及平台报不出当前屏
    /// （<see cref="GetCurrentDisplay"/> 为 <c>null</c>，见其降级说明）时都<b>不报</b>。
    /// 所以订阅方可以直接把它当成"我的屏变了"来用，不需要再去重。
    /// </para>
    ///
    /// <para>
    /// <b>为什么它可以在窗口上，而 <see cref="IDisplayProvider.Changed"/> 不行</b>：
    /// 后者是<b>进程级</b>事实（这台机器有哪几块屏），挂到窗口上会退化成"每个窗口一份、
    /// 多窗口时重复通知"；而"<b>这个</b>窗口在哪块屏上"本来就是<b>每窗口各一份</b>的事实 ——
    /// 多窗口应用里两个窗口可以同时待在不同的屏上，合并反而会丢掉信息。
    /// </para>
    ///
    /// <para>
    /// <b>与 DPI 变化的关系</b>：跨屏时若两屏缩放不同，平台还会另外触发
    /// DPI 变化那条通路（<c>IView.InvalidateLayoutForDensityChange()</c> 重放布局）——
    /// 两件事正交：本事件管"换到哪块屏了"，那条管"平台编码要重算"。
    /// </para>
    ///
    /// <para>
    /// <b>触发时机与线程</b>：由 Core 在平台汇报位置变化时同步解析并比较，所以在
    /// <b>UI 线程</b>上触发，且发生在 <see cref="LocationChanged"/> 之后。
    /// 单屏平台（移动端 / Wasm）永远不会触发 —— 那是如实回答"这里没有换屏这回事"，
    /// 不是缺实现。
    /// </para>
    ///
    /// <para>
    /// <b>没有配套的 <c>OnCurrentDisplayChanged</c> 触发器</b>（与其它 <c>On*</c> 不同）：
    /// 触发条件需要"解析当前屏 + 与上一块比较"，这份状态只该由 Core 持有 ——
    /// 让桥接层自己构造 <see cref="CurrentDisplayChangedEventArgs"/> 会绕过去重、
    /// 给出与 <see cref="GetCurrentDisplay"/> 不一致的答案。
    /// 平台侧只需要照常汇报 <see cref="LocationChanged"/>，这一条自动跟着走。
    /// 将来若出现"位置没变却也换了屏"的平台，再按需补触发器不迟。
    /// </para>
    /// </summary>
    event EventHandler<CurrentDisplayChangedEventArgs>? CurrentDisplayChanged;

    // —— P0 状态属性 ——
    WindowState WindowState { get; set; }
    bool TopMost { get; set; }
    bool ShowInTaskbar { get; set; }
    ImageSource? Icon { get; set; }

    // MinWidth / MinHeight / MaxWidth / MaxHeight **刻意不在这里重复声明** ——
    // 它们已经定义在 IView 上（IWindow : IView），是**同一个属性**，不是两个。
    //
    // 为什么合并成一个（2026-09-18）：Window : View，而 View 实现 IView。若 IWindow 再声明一遍
    // 同名的四个成员，Window 上就会同时存在"布局的下限"与"平台窗口的下限"两套存储，
    // 用户设了 A 生效的可能是 B —— 这正是最难查的一类缺陷（且 C# 只会给一个 hiding 警告）。
    //
    // 合并后一个属性兼任两件事，与 WPF 把 MinWidth 定义在 FrameworkElement 上、
    // Window 直接继承是同一形态：
    //   ① 布局下限：View.ClampAxis 直接读它，八个平台一致生效（纯 Core）；
    //   ② 平台窗口下限：各桥的 WindowMapper 把同名键映射到 MapMinSize，管的是"用户拖不小"。
    // ②只有 WinForms / GTK3 / macOS / Wasm 四条键都落地（Wasm 的语义被翻译成"页面可滚"）；
    // GTK4 只落地下限（MapMaxSize 是空的）；WinUI / Android / iOS 是空实现，
    // 原因写在各自的 MapMinSize 里 —— **不是漏实现，但也不等于支持**（别数键的命中次数）。

    // —— P1 外观 / 尺寸 / 启动位置 ——
    ResizeMode ResizeMode { get; set; }
    WindowStyle WindowStyle { get; set; }
    /// <summary>Uniform opacity (0–1) of the platform window/content root. This does not enable
    /// per-pixel desktop transparency or input passthrough; system decorations may remain opaque.</summary>
    double Opacity { get; set; }
    StartPosition StartPosition { get; set; }
    bool IsVisible { get; set; }

    // —— P2 Core：通用概念 ——
    /// <summary>
    /// 是否显示控制按钮区（最大化 / 最小化 / 关闭按钮）。
    /// WinForms 原生支持；WinUI 使用 Presenter 近似实现，无 1 对 1 API。
    /// </summary>
    bool ControlBox { get; set; }

    /// <summary>是否显示并启用最大化按钮。</summary>
    bool MaximizeBox { get; set; }

    /// <summary>是否显示并启用最小化按钮。</summary>
    bool MinimizeBox { get; set; }

    /// <summary>窗口客户区宽度（不含标题栏与边框）。由桥接层在运行时回写，用户侧只读。</summary>
    double ClientWidth { get; set; }

    /// <summary>窗口客户区高度。由桥接层在运行时回写，用户侧只读。</summary>
    double ClientHeight { get; set; }

    // —— 自定义标题栏（模型 B：标题带内容由 Core 布局，系统按钮区由桥接侧保留）——

    /// <summary>
    /// 标题栏内容视图。默认 <c>null</c> = 系统标题栏（不干预）。
    /// 设为非空即进入"自定义标题栏"模式：系统装饰收缩为"只保留系统按钮"
    /// （关闭 / 最大化 / 最小化仍由系统绘制与命中），标题带成为本视图的专属区域，
    /// 由 Core 完成整棵子树的 Measure / Arrange，与 <see cref="Content"/> 同一套布局语义。
    ///
    /// <para>
    /// <b>客户区口径</b>：默认 <see cref="WindowTitleBarLayoutMode.Separate"/> 时正文避让标题带；
    /// <see cref="WindowTitleBarLayoutMode.Overlay"/> 时正文延伸到标题下方，
    /// <see cref="ClientHeight"/> 包含被标题覆盖的部分。标题内容仍使用独立的布局槽位。
    /// </para>
    ///
    /// <para>
    /// <b>标题带几何由平台发布</b>：RequestedTitleBarHeight 提供请求，平台保留原生最小高度，
    /// 回写 TitleBarHeight 和 TitleBarLayout。Core 使用快照的 ContentBounds 尺寸排布本视图，
    /// 平台把内容宿主放在该矩形的位置，系统按钮占位不会被重复计算。
    /// </para>
    ///
    /// <para>
    /// <b>窗口标题文字不再自动渲染</b>：系统装饰只剩按钮（WinUI / macOS 隐藏标题文字、
    /// GTK 的 HeaderBar 不设标题），<see cref="Title"/> 仍然生效于任务栏 / 窗口切换器等
    /// 系统表面，但标题带里显示什么文字由本视图自己负责 —— 想要标题就在内容里放文本。
    /// 这与"用户完全接管标题带"的语义一致：系统自动画的标题会与自定义内容叠印。
    /// </para>
    ///
    /// <para>
    /// <b>拖拽与交互</b>：标题带的空白区域负责拖动窗口（各平台由系统机制接管：
    /// WinUI <c>SetTitleBar</c>、macOS <c>mouseDownCanMoveWindow</c>、GTK HeaderBar 原生行为），
    /// 带内的交互控件（按钮等）仍正常接收点击 —— 平台侧负责把命中让回给它们。
    /// </para>
    ///
    /// <para>
    /// <b>能力边界与降级</b>：用 <see cref="IsTitleBarCustomSupported"/> 查询后再设置。
    /// 移动端和 Wasm 通过安全区内的应用标题带承载自定义内容，
    /// 系统状态栏及浏览器外部窗口装饰不属于应用标题带。
    /// </para>
    /// </summary>
    IVirtualView? TitleBarContent { get; set; }

    /// <summary>
    /// 当前标题带高度（逻辑像素）。由桥接层在标题栏装配与尺寸变化时回写，
    /// 用户侧只读；<c>0</c> = 未启用自定义标题栏、全屏隐藏标题带或平台不支持。
    /// Core 在 <see cref="IView.Measure"/> / <see cref="IView.Arrange"/> 中用它约束
    /// <see cref="TitleBarContent"/>。
    /// </summary>
    double TitleBarHeight { get; set; }
    double RequestedTitleBarHeight { get; set; }
    WindowTitleBarLayout TitleBarLayout { get; set; }
    Rect? CaptionButtonsArea { get; set; }
    Thickness CaptionButtonsMargin { get; set; }
    WindowCaptionButtons VisibleCaptionButtons { get; set; }
    WindowCaptionButtons EnabledCaptionButtons { get; set; }
    WindowCaptionButtonMode CaptionButtonMode { get; set; }
    /// <summary>Native full-screen presentation, independent of the normal/maximized restoration state.</summary>
    bool IsFullScreen { get; set; }
    WindowFullScreenStatus FullScreenStatus { get; }
    event EventHandler? FullScreenStatusChanged;
    /// <summary>Platform acknowledgement. Application code observes FullScreenStatus.</summary>
    void OnFullScreenStatusChanged(WindowFullScreenStatus status);
    WindowTitleBarLayoutMode TitleBarLayoutMode { get; set; }
    /// <summary>Use mounted drawing content's interaction geometry when InputRegion is null. Default false.</summary>
    bool AutoInputRegion { get; set; }

    /// <summary>查询当前运行环境（OS + 平台 Bridge）是否支持自定义标题栏。</summary>
    bool IsTitleBarCustomSupported();

    // —— 归属关系 ——

    /// <summary>
    /// 本窗口的<b>所有者</b>窗口。默认 <c>null</c>（无主，独立窗口）。
    ///
    /// <para>
    /// <b>这是"消灭孤儿窗口"的声明式入口</b>：设了它，所有者关闭时本窗口跟着关 ——
    /// 而且<b>先让本窗口走完自己的 <see cref="Closing"/></b>（有取消的机会），再收尾。
    /// 这比手写 <c>owner.Closed += (_, _) =&gt; child.Close();</c> 更可靠：手写那套每开一个
    /// 附属窗口就要记得补一次，忘了就漏出一个既无任务栏入口、又无父窗口的幽灵窗口，
    /// 用户只能靠任务管理器结束进程。
    /// </para>
    ///
    /// <para>
    /// <b>能力边界</b>：级联关闭由 Core 统一实现。四个桌面桥把本属性映射为原生归属，
    /// 提供相对所有者的 Z 序：WinForms 为 Form.Owner，WinUI 为 Win32 owner（GWLP_HWNDPARENT），
    /// GTK3/GTK4 为 transient-for，macOS 为 child window（仅在两个窗口都在屏上时挂接，
    /// 子窗口隐藏／关闭前解除）。Android、iOS、Wasm 只有一个窗口，没有原生归属。
    /// 可通过 handler 的 <see cref="INativeWindowOwner"/> 查询原生归属是否已应用。
    /// 原生 Owner 不是全局置顶；需要全局置顶时使用 <see cref="TopMost"/>。
    /// </para>
    ///
    /// <para>
    /// <b>为什么恰恰是"级联关闭"不需要平台配合</b>：它是 <b>Core 侧</b>的能力，
    /// 由窗口登记册（<see cref="IWindowManager"/>）实现 —— 判据是"所有者不在登记册里"，
    /// 完全不碰原生机制，所以八个平台行为一致。
    /// 而跟随显示 / Z 序必须落到原生（Win32 的 owner 窗口、macOS 的
    /// <c>AddChildWindow</c>、GTK 的 transient-for），四个桌面桥均已映射（见上）。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="AppExitMode"/> 的分工</b>：本属性管"<b>谁带谁走</b>"，
    /// 退出策略管"<b>窗口没了之后进程要不要收摊</b>"。两者正交，配合使用最完整 ——
    /// 只设退出策略而不设 Owner 时，子窗口是被"进程结束"顺带带走的（没走各自的 Closing）；
    /// 声明了 Owner 则是子窗口先各自走完 Closing 再一起退出。
    /// </para>
    ///
    /// <para>
    /// <b>不参与属性值继承</b>：这是个纯粹的<b>关系</b>，不是可继承的外观 / 行为属性。
    /// 别指望"给主窗口设一次，所有子窗口自动认它"—— 每个附属窗口各自声明自己的所有者，
    /// 这正是"归属"该有的明确程度。
    /// </para>
    ///
    /// <para>
    /// <b>环形引用不会死循环</b>：A 的 Owner 是 B、B 的 Owner 又是 A 属于用法错误，
    /// 但框架不会因此卡死 —— 级联与排序都对环做了截断（见登记册的 owner 链深度上限）。
    /// 不过这种情况下"谁先关"没有确定答案，别这么写。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>一个可预期的后果</b>：级联的判据是"所有者<b>不在登记册里</b>"，
    /// 而登记册不记历史。所以若把 Owner 指向一个<b>从未 <c>Show()</c> 过</b>的窗口，
    /// 本窗口会在任何一次关闭事件之后被当作孤儿收掉。语义上说得通（主人不在，
    /// 自然无人照看），但写代码时应当避免。
    /// </para>
    /// </summary>
    IWindow? Owner { get; set; }

    // —— 行为 ——
    void Activate();
    void Close();
    void Show();
    void Hide();

    /// <summary>
    /// 本窗口当前持有焦点的视图；没有则为 <c>null</c>。
    ///
    /// <para>
    /// 内置 View 使用共享焦点记录并逐次验证窗口祖先链，普通按键查询为 O(depth)，
    /// 不扫描其它 Surface。无内置焦点记录时保留第三方 IView 内容树查询兼容路径。
    /// </para>
    ///
    /// <para>
    /// <b>焦点是进程级唯一的</b>（同一时刻只有一把键盘），但"窗口失焦不改变
    /// 窗口内的焦点记录" —— 与 WPF 的 focus scope 同语义：切走再切回来，
    /// 焦点还在原来那个视图上。直属 TitleBarContent 也可参与窗口路由；
    /// 脱离窗口或已销毁的视图不作为路由起点。
    /// </para>
    /// </summary>
    IView? FocusedView { get; }

    // —— 键盘 ——
    //
    // ⚠️ 这里**不再重复声明** KeyDown / KeyUp / OnKeyDown / OnKeyUp ——
    // 它们由 IView 提供，IWindow 直接继承（与 Min/Max 合并进 IView 同一次处置）。
    //
    // 为什么必须合并：IWindow 曾把四个成员又声明了一遍，于是 IWindow 上的
    // KeyDown 与继承来的 IView.KeyDown **是两个接口成员**（编译器只给一条 CS0108
    // 隐藏警告 —— 在 Release 下因为 TreatWarningsAsErrors 直接让构建失败；
    // 而实现类若各写一份事件字段，就会出现"经 IWindow 订阅的处理器永远不触发"
    // 这种运行期无从察觉的错）。既然"按键"是每个视图都有的概念，声明就只能有一份。
    //
    // 窗口在这个概念里的**特殊之处只有语义，没有成员**：
    // 它是按键路由的最后一层 —— 焦点视图及其祖先链都没置 Handled、且不是被 Tab 遍历
    // 消费的按键，才会落到窗口自己的 KeyDown；窗口级拿到时已无上层可冒泡。
    //
    // 完整路由（实现见 Window.OnKeyDown）：
    //   ① 焦点视图 → 沿可视树向上冒泡，任一层 Handled 即停；
    //   ② 仍未处理且键位是 Tab：执行 Tab 遍历（Shift+Tab 反向），移动焦点并置 Handled ——
    //      遍历序为可视树深度优先（与子视图绘制顺序同一份次序）；
    //   每层先 KeyDown，再本地 InputBindings；DrawingContentView 先交给自己的 Scene。
    //   ③ 仍未处理：触发窗口级 IView.KeyDown，再窗口 InputBindings。
    //   IME 与编辑器预留键不执行 InputBindings；Ctrl/Alt/Cmd+Tab 不执行普通 Tab 遍历。
    //
    // 桥侧的调用姿势（八个桥一致）：原生键盘事件 → KeyEventArgs（译不出的键报
    // Key.None，不猜）→ IView.OnKeyDown / OnKeyUp → 回读 Handled 决定吃不吃原生事件
    // （Wasm 是 preventDefault()，桌面端是不再继续原生默认处理）。

    // —— P0 / P1 事件 ——
    event EventHandler<WindowClosingEventArgs>? Closing;
    event EventHandler? Closed;
    event EventHandler? Activated;
    event EventHandler? Deactivated;
    event EventHandler? LocationChanged;
    /// <summary>The window became visible. On some platforms no drawing surface or client size exists yet: use SizeChanged
    /// for the size and DrawingScene.RequestAnimationFrame to act right before the first picture.</summary>
    event EventHandler? Shown;
    event EventHandler? Hidden;

    // 「平台已就绪」不写在本接口的子句里，而是从 IPlatformInitialized 继承下来：它与上面那
    // 七个**不是同一类事实**（那七个报"窗口发生了什么"，每个桥都在同一批原生事件里报得出；
    // 它报的是"平台从此答得出只有原生控件才知道的问题"，通常更晚）。
    //
    // ★ 它**只对原生窗口成立**，所以实现者是 Window（不是 View）：八个桥的上报点全部是窗口
    // 视图，没有一个桥会为"某个控件"报这件事。挂在 IView / View 上会让一整族控件长出一个
    // 永不触发的成员 —— 那正是 2026-09-30 把它从 View 收窄到这里的原因，完整取舍见该接口。
    //
    // 继承过来是为了让 IWindow 型引用直接可用 —— 桥侧因此不需要任何改写：五个 handler 的
    // 虚视图类型本来就是 IWindow，三个移动端本来就用 `mainView is IWindow windowView`。

    // —— 事件触发方法（由桥接层在原生事件触发时调用）——
    void OnClosing(WindowClosingEventArgs e);
    void OnClosed(EventArgs e);
    void OnActivated(EventArgs e);
    void OnDeactivated(EventArgs e);
    void OnLocationChanged(EventArgs e);
    void OnShown(EventArgs e);
    void OnHidden(EventArgs e);

    // 平台就绪的触发方法（void OnPlatformInitialized()）也来自 IPlatformInitialized，
    // 由 Window 实现。

    // —— 材质 / 背景 ——
    // 窗口的背景<color>不再</color>由本接口单独提供 —— 它继承自 IView.Background，
    // 与所有其他视图共用同一套 Brush 语义。这是有意的收敛：
    // 窗口背景曾经是一个只有 Window 才有的 Color 属性，导致"给窗口设背景"
    // 和"给其他元素设背景"是两套完全不同的 API，且后者根本不存在。
    //
    // 注意 null 的语义与旧的 BackgroundColor 不同：旧的 null = 用系统默认背景色，
    // 新的 null = 不干预（框架不去写背景，交给平台自身外观）。
    // "想要系统默认"这个意图请表达为不设 Background，即保持默认。

    /// <summary>
    /// 窗口背景材质意图。Transparent 启用透明表面；None 恢复平台默认材质。
    /// 桌面逐像素透明还要求兼容的绘制承载、透明内容及平台要求的无边框配置。
    /// 使用 RenderApplication.GetWindowCapabilities 检查所选后端与窗口配置；不自动切换绘制模式。
    /// Android／iOS 的透明背景及 Wasm 的透明 DOM 不表示桌面窗口穿透能力。
    ///
    /// <para>
    /// <b>与 <see cref="IView.Background"/> 的分工与优先级</b>：本属性描述的是
    /// <b>窗口表面自身的性质</b>（这块玻璃是磨砂的还是透明的），属于窗口合成；
    /// <c>Background</c> 是<b>画在这个表面上的填充</b>。
    /// 两者冲突时 <c>Background</c> 胜 —— 设了显式填充（<b>不论本平台能否画出该形态</b>）时，
    /// 本属性的透明意图不再生效。z 序固定为：材质在最底、填充覆盖其上、内容永远在最上。
    /// 详见 <see cref="IView.Background"/> 里那三条跨平台约定。
    /// </para>
    /// </summary>
    WindowBackdropKind Backdrop { get; set; }

    /// <summary>The window's native application menu (standard NativeMenu); null shows none.</summary>
    INativeMenu? NativeMenu { get; set; }

    /// <summary>查询当前运行环境（OS + 平台 Bridge）是否支持指定材质。</summary>
    bool IsBackdropSupported(WindowBackdropKind kind);

    // —— 窗口形状（异形窗口的第一块：圆角）——

    /// <summary>
    /// 窗口四角的圆角半径（逻辑像素，四角一致）。默认 0 = 不裁剪。
    ///
    /// <para>
    /// 本属性请求平台窗口轮廓；透明自绘窗口也可在内容层绘制任意圆角和曲线。
    /// 内容层 Alpha 不等于输入区域：透明角是否点击穿透应查询 InputRegion 能力，
    /// 原生装饰、阴影及缩略图仍遵守平台窗口规则。不得用内容层裁剪推断系统命中行为。
    /// </para>
    ///
    /// <para>
    /// <b>平台实现差异（用 <see cref="IsShapeSupported"/> 查询后按能力降级）</b>：
    /// WinForms / WinUI（Win11）→ DWM 系统圆角，<b>半径被量化</b>为系统定义的两档圆角，
    /// 任意大于 0 的值都得到同一个系统圆角；macOS → 内容视图层裁剪（半径精确），
    /// 但要"真透出桌面"需配合 <see cref="Backdrop"/> = Transparent；GTK3 → 圆角矩形
    /// region 近似（视觉与输入一起裁），边缘硬而无 AA，且 Wayland 下静默失效；
    /// WASM → CSS border-radius（命中测试跟随）；GTK4 / 移动端 → 不支持，静默无效果。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="IView.Background"/> 的关系</b>：本属性只负责"裁"，
    /// 不管"裁掉之后露什么"。被裁掉的角落在合成器圆角平台（Win11）透出桌面；
    /// 在内容层裁剪平台（macOS / GTK3）露的是窗口自身表面 —— 想让那里透明，
    /// 是 <see cref="Backdrop"/> = Transparent 的职责，两者正交、可独立使用。
    /// </para>
    /// </summary>
    double CornerRadius { get; set; }

    /// <summary>查询当前运行环境（OS + 平台 Bridge）是否支持指定档位的窗口形状能力。</summary>
    bool IsShapeSupported(WindowShapeKind kind);

    /// <summary>
    /// 窗口的自由形状：一组基本形状的并集轮廓（相对客户区坐标），设 <c>null</c> 恢复矩形。
    /// 模型与坐标约定的完整论证见 <see cref="WindowShape"/>。
    ///
    /// <para>
    /// <b>语义：视觉与输入一起裁</b> —— 轮廓外的部分既看不见也点不到（点穿透到下方
    /// 窗口）。这是"异形挂件"的核心诉求，区别于内容层画形状（只裁视觉）。
    /// 支持 <see cref="WindowShapeKind.Region"/> 档位的平台才生效，其余静默无效果；
    /// 用 <c>IsShapeSupported(WindowShapeKind.Region)</c> 查询后按能力降级。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="CornerRadius"/> 的关系</b>：两者正交、可叠加 —— 圆角是"矩形轮廓
    /// 的圆化"（有系统档位支持，如 Win11 DWM），Shape 是任意并集轮廓（region 档位）。
    /// 同时设置时 Shape 的并集内不再另行圆化，形状表达交给 Shape；圆角继续作用于
    /// Shape 之外没有覆盖到的语义（对支持方而言只是冗余，不冲突）。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="IsInputTransparent"/> 的优先级</b>：穿透赢过形状 ——
    /// <c>IsInputTransparent = true</c> 时整窗不吃输入，Shape 只剩视觉裁剪。
    /// 该优先级已在 GTK3 桥接（唯一同时动两个 region 的平台）实现为硬规则，
    /// 其余平台二选一不冲突。
    /// </para>
    /// </summary>
    WindowShape? Shape { get; set; }

    // —— 输入命中（桌面挂件骨架的第一块）——

    /// <summary>
    /// 整个窗口是否<b>不接收</b>鼠标与键盘，把输入事件让给下方的窗口。
    /// 默认 <c>false</c>（正常接收输入）。
    ///
    /// <para>
    /// <b>这是"整窗"级别的开关，不是"按区域"</b>：<c>true</c> 时窗口内
    /// <b>所有内容</b>（包括按钮、输入框）都点不到 —— 它表达的是
    /// "这块玻璃只负责显示，不参与交互"这个意图，也就是纯展示型桌面挂件的形态。
    /// "透明处穿透、有内容处仍可点"由独立的 <see cref="InputRegion"/> 指定，
    /// 与本属性正交；整窗穿透开启时优先于该区域。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="Backdrop"/> / <see cref="Opacity"/> 正交</b>：
    /// 那两个管的是"看起来怎么样"（视觉），本属性管的是"点得到点不到"（命中测试）。
    /// 一个不透明的窗口同样可以设为不吃输入 —— 两者互不隐含。
    /// 特别提醒：<c>Backdrop = Transparent</c> 只表达"表面透明"的视觉意图，
    /// <b>不会</b>顺带让窗口不吃输入（反之亦然），这条边界必须守住 ——
    /// 让视觉语义去顺手开关输入语义，正是 WinForms 上
    /// <c>AllowTransparency</c> 那个"整窗全透" bug 的成因。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="TopMost"/> 的关系</b>：两者常一起用（置顶 + 不挡点击 = 挂件），
    /// 但彼此独立，可以任意组合。
    /// </para>
    ///
    /// <para>
    /// <b>能力边界</b>：这是个<b>窗口级</b>概念。移动端（iOS / Android）不存在
    /// 多窗口叠放与"穿透到下方窗口"的语义，Bridge 侧不注册本键，
    /// 设置后静默无效果（缺键 → <c>Invoke</c> 返回 false，不抛异常），
    /// 与 <see cref="IBackgroundSetter"/> 的硬约束一致。
    /// 桌面平台里若某平台无对应原生能力（如 WinUI 需回退到 Win32 互操作），
    /// 同样降级为无效果而<b>绝不抛异常</b>。
    /// </para>
    /// </summary>
    bool IsInputTransparent { get; set; }
    /// <summary>Explicit client-area input region, independent of visual alpha. Null restores default input; IsInputTransparent wins.</summary>
    WindowInputRegion? InputRegion { get; set; }
}
