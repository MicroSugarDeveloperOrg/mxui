using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui;

public interface IMxuiApplication : IFontRegistryProvider, IDrawingDataTemplateHost
{
    DrawingResourceDictionary Resources { get; }
    DrawingStyleCollection Styles { get; }
    ThemeVariant RequestedThemeVariant { get; set; }
    ThemeVariant ActualThemeVariant { get; }
    event EventHandler? RequestedThemeVariantChanged;
    bool TryFindResource(object key, out object? value);
    IViewHandlerProvider ViewHandlerProvider { get;}
    IApplicationLifeCycle LifeCycle { get;}

    IMxuiDispatcher Dispatcher { get;}


    IVirtualView MainView { get; set; }
    ITrayIcon? TrayIcon { get; }

    /// <summary>
    /// 屏幕服务：枚举本机显示器、按坐标查屏、订阅屏幕变化。
    ///
    /// <para>
    /// <b>为什么挂在应用上</b>：屏幕枚举是<b>操作系统自身的能力</b>，与有没有窗口无关 ——
    /// 它既不归窗口，也不该是某个类型的静态成员（那等于在接口之外另开一套全局状态）。
    /// 应用是进程里唯一天然单例的东西，所以这里就是它的位置：
    /// <c>MxuiApplication.SharedApplication.Displays.GetAllDisplays()</c>。
    /// </para>
    ///
    /// <para>
    /// <b>永远非 <c>null</c></b>：桥接层没接上时给的是一个恒为空的兜底实现，
    /// 查询返回空列表 / <c>null</c>、<see cref="IDisplayProvider.IsSupported"/> 为 <c>false</c>。
    /// 判断"平台到底接没接上"请查那一位，不要靠"列表为空"去猜。
    /// </para>
    ///
    /// <para>
    /// 平台侧实现由 <c>ApplicationBuilder.UseDisplays&lt;T&gt;()</c> 注册，
    /// <c>Build()</c> 时挂进来。与 <see cref="Dispatcher"/> 一样是可选的。
    /// </para>
    /// </summary>
    IDisplayProvider Displays { get; }

    /// <summary>
    /// 系统主题服务：读系统的深浅色方案、订阅切换事件。
    ///
    /// <para>
    /// <b>为什么挂在应用上</b>：与 <see cref="Displays"/> 同一条理由 ——
    /// 系统主题是<b>操作系统级事实</b>，与有没有窗口无关，也不该是静态成员：
    /// <c>MxuiApplication.SharedApplication.SystemTheme.GetCurrentTheme()</c>。
    /// 值域只有 <see cref="SystemTheme.Light"/> / <see cref="SystemTheme.Dark"/>
    /// （各平台"没设置"的原生语义在桥内收敛为 Light），
    /// </para>
    ///
    /// <para>
    /// <b>永远非 <c>null</c></b>：桥接层没接上时 <see cref="ISystemThemeProvider.IsSupported"/>
    /// 为 <c>false</c>、<see cref="ISystemThemeProvider.GetCurrentTheme"/> 返回 <c>null</c>（不抛）。
    /// 平台侧实现由 <c>ApplicationBuilder.UseSystemTheme&lt;T&gt;()</c> 注册，
    /// <c>Build()</c> 时挂进来。与 <see cref="Dispatcher"/> 一样是可选的。
    /// </para>
    /// </summary>
    ISystemThemeProvider SystemTheme { get; }

    /// <summary>
    /// 系统剪切板服务：读、写、以及订阅内容变化。
    ///
    /// <para>
    /// <b>为什么挂在应用上</b>：与 <see cref="Displays"/> 同一条理由 ——
    /// 系统剪切板是<b>操作系统级的单一事实</b>（进程里只有一块），与有没有窗口无关，
    /// 也不该是静态成员：<c>MxuiApplication.SharedApplication.Clipboard.GetTextAsync()</c>。
    /// </para>
    ///
    /// <para>
    /// <b>永远非 <c>null</c></b>：桥接层没接上时给的是一个恒为空的兜底实现，
    /// 读写返回 <c>false</c> / <c>null</c>、<see cref="IClipboardProvider.IsSupported"/> 为
    /// <c>false</c>。判断"平台到底接没接上"请查那一位，不要靠"读回 null"去猜
    /// （剪切板为空也读回 null）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>必须在 UI 线程上调用</b>（WinForms 要 STA、Android 要主线程、GTK 要持锁）——
    /// 框架不做跨线程编排。
    /// <see cref="IClipboardProvider.Changed"/> 则可能来自任意线程，要读写请先回 UI 线程。
    /// </para>
    ///
    /// <para>
    /// 平台侧实现由 <c>ApplicationBuilder.UseClipboard&lt;T&gt;()</c> 注册，
    /// <c>Build()</c> 时挂进来。与 <see cref="Dispatcher"/> 一样是可选的。
    /// </para>
    ///
    /// <para>
    /// <b>这是唯一入口</b>：曾并存的虚拟对象入口（<c>Clipboard.Shared</c> + Handler）
    /// 已于 2026-09-29 整体移除（契约测试钉着"别长回来"）。
    /// </para>
    /// </summary>
    IClipboardProvider Clipboard { get; }

    /// <summary>The application service for opening, selecting folders, and saving files.</summary>
    IFileDialogService FileDialogs { get; }

    /// <summary>The application service for presenting message boxes.</summary>
    IMessageBoxService MessageBoxes { get; }

    /// <summary>
    /// OS 级拖放服务（v1 = 接收侧）：别的应用往本应用窗口里拖文本时，
    /// 桥接层把它翻译成 <see cref="Input.IDropTarget"/> 的事件流。
    ///
    /// <para>
    /// <b>与应用内拖拽的关系</b>：两者<b>共用同一套目标控制器</b> —— 应用侧
    /// <c>view.EnableDropTarget()</c> 注册的控制器，既收应用内拖拽的 Enter/Over/Drop，
    /// 也收 OS 级拖入的同一组事件，消费代码不需要区分来源。
    /// </para>
    ///
    /// <para>
    /// <b>永远非 <c>null</c></b>：桥接层没注册（<c>UseDragDrop&lt;T&gt;()</c> 缺席）时
    /// <see cref="IDragDropProvider.IsSupported"/> 为 <c>false</c>、桥不接原生拖放 ——
    /// 应用内拖拽照常工作，两者互不依赖。v1 载荷只有文本。
    /// </para>
    /// </summary>
    IDragDropProvider DragDrop { get; }

    /// <summary>
    /// 键盘查询服务：查询"此刻某个键按着没有"。
    ///
    /// <para>
    /// <b>为什么挂在应用上</b>：与 <see cref="Displays"/> 同一条理由 ——
    /// 键盘此刻的全局状态是<b>操作系统级事实</b>，与有没有窗口无关，也不该是静态成员：
    /// <c>MxuiApplication.SharedApplication.Keyboard.IsKeyDown(Key.ControlKey)</c>。
    /// 注意它只覆盖"查询"；按键"发生了"（事件）走
    /// <see cref="IView.KeyDown"/> / <see cref="IView.KeyDown"/> 那条路由通道，互不替代。
    /// </para>
    ///
    /// <para>
    /// <b>永远非 <c>null</c></b>：桥接层没接上时 <see cref="IKeyboardProvider.IsSupported"/>
    /// 为 <c>false</c>、<see cref="IKeyboardProvider.IsKeyDown"/> 恒 <c>false</c>（不抛）。
    /// 平台侧实现由 <c>ApplicationBuilder.UseKeyboard&lt;T&gt;()</c> 注册，
    /// <c>Build()</c> 时挂进来。与 <see cref="Dispatcher"/> 一样是可选的。
    /// </para>
    /// </summary>
    IKeyboardProvider Keyboard { get; }

    /// <summary>
    /// 全局指针状态服务：跨窗口、跨平台地缓存鼠标/触摸/笔/手势的当前状态快照。
    ///
    /// <para>
    /// <b>为什么挂在应用上</b>：与 <see cref="Displays"/> 同一条理由 ——
    /// 鼠标只有一个，按钮和修饰键不依赖窗口，是<b>操作系统级事实</b>，
    /// 不属于任何一个窗口，也不该是某个类型的静态成员。
    /// 应用是进程里唯一天然单例的东西，所以这里就是它的位置：
    /// <c>MxuiApplication.SharedApplication.PointerState.Current</c>。
    /// </para>
    ///
    /// <para>
    /// <b>永远非 <c>null</c></b>：实例从应用构造起就存在（同 <see cref="Displays"/> 的兜底规则），
    /// 桥接层没接上时只表现为 <see cref="PointerStateService.Current"/> 返回 <c>null</c>
    /// （尚无任何数据），而不是调用点上的 <c>NullReferenceException</c>。
    /// 平台侧的指针事件转发由各桥的 PanelHandler 自行挂接（事件通道，全平台可用）；
    /// "跨应用持续监控"那一条通道走 <see cref="PointerMonitor"/>。
    /// </para>
    ///
    /// <para>
    /// <b>快照从哪条通道来</b>看 <see cref="PointerState.Source"/> ——
    /// <see cref="PointerSource.Event"/> 是视图本地坐标，<see cref="PointerSource.Poll"/>
    /// 是屏幕坐标。两者互不替代，<see cref="PointerStateService.Current"/> 取更新的那一份。
    /// </para>
    /// </summary>
    IPointerStateProvider PointerState { get; }

    /// <summary>
    /// 全局指针监控服务：<b>跨应用持续监控</b>指针位置与按键状态（屏幕坐标），
    /// 以及"变了就知道"的通知。
    ///
    /// <para>
    /// <b>为什么挂在应用上</b>：与 <see cref="Displays"/> 同一条理由 ——
    /// "指针此刻在系统哪儿"是<b>操作系统级事实</b>，与有没有窗口无关：
    /// <c>MxuiApplication.SharedApplication.PointerMonitor.Poll()</c>。
    /// </para>
    ///
    /// <para>
    /// <b>永远非 <c>null</c></b>：实例从应用构造起就存在（同 <see cref="Displays"/> 的兜底规则）。
    /// 宿主没注册平台实现时 <see cref="IPointerMonitorProvider.IsSupported"/> 为 <c>false</c>、
    /// <see cref="IPointerMonitorProvider.Poll"/> 返回 <c>null</c>、<c>Changed</c> 永不触发（不抛）。
    /// 平台侧实现由 <c>ApplicationBuilder.UsePointerMonitor&lt;T&gt;()</c> 注册，
    /// <c>Build()</c> 时挂进来。与 <see cref="Dispatcher"/> 一样是可选的。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>判断"本平台能做到什么"要读两处，别只看一处</b>：
    /// <see cref="IPointerMonitorProvider.IsSupported"/> 只说"宿主注册了没"，
    /// <see cref="IPointerMonitorProvider.Mode"/> 才说"注册了的话能做到哪一档" ——
    /// <see cref="PointerMonitorMode.None"/> 是合法的降级答案
    ///（iOS / Android / Wayland / GTK3 属此列），
    /// 这时应用窗口内的 <see cref="PointerState"/> 事件通道照常工作。
    /// 逐平台能力与理由见各桥的 <c>PointerMonitorProvider</c>。
    /// </para>
    ///
    /// <para>
    /// <b>订阅即开始</b>：订阅 <see cref="IPointerMonitorProvider.Changed"/> 会让 Core
    /// 自动调 <see cref="IPointerMonitorProvider.StartWatching"/>（没人订阅时自动停）。
    /// 只想按需读一次就调 <see cref="IPointerMonitorProvider.Poll"/>，不必订阅、也不会启动监控。
    /// </para>
    /// </summary>
    IPointerMonitorProvider PointerMonitor { get; }

    /// <summary>
    /// <b>控件族能力</b>的查表口：按契约类型取出本平台接上的实现
    /// （当下有 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c> 与
    /// <c>IMeasureCapability&lt;ImageSource&gt;</c>）。
    ///
    /// <para>
    /// <b>为什么不是一个能力一个命名属性</b>：控件族能力随控件族增长而增长 ——
    /// 每多一种"内容可测量"的控件就多一个，而这类接口<b>无法提前穷举</b>。
    /// 逐个加属性会让本接口与装配层随控件族数量线性膨胀，所以它们统一走
    /// <see cref="ICapabilityRegistry"/>：<b>契约类型即键</b>，
    /// 新增能力不再触碰本接口、<c>MxuiApplication</c> 与 <c>ApplicationBuilder</c>。
    /// </para>
    ///
    /// <para>
    /// 与之相对，<b>OS 级能力仍保留命名属性</b>（<see cref="Displays"/>、
    /// <see cref="Keyboard"/>、<see cref="SystemTheme"/>、<see cref="PointerState"/>、
    /// <see cref="PointerMonitor"/>）—— 它们是操作系统自己的事实，数量<b>有上限</b>，
    /// 可发现性比通用性值钱。
    /// </para>
    ///
    /// <para>
    /// <b>永远非 <c>null</c></b>：没接上平台实现时 <c>Get&lt;T&gt;()</c> 返回框架的兜底实例 ——
    /// <see cref="ICapability.IsSupported"/> 为 <c>false</c>、查询返回安全值（不抛），
    /// 控件退回"显式尺寸，没设即 0"的行为。判断"平台到底接没接上"请查
    /// <see cref="ICapability.IsSupported"/>，不要靠返回值去猜。
    /// </para>
    ///
    /// <para>
    /// 平台侧实现由 <c>ApplicationBuilder.UseCapability&lt;TCapability&gt;(...)</c> 注册，
    /// <c>Build()</c> 时灌进表里。与 <see cref="Dispatcher"/> 一样是可选的。
    /// </para>
    /// </summary>
    ICapabilityRegistry Capabilities { get; }

    /// <summary>
    /// 窗口登记册：本进程里还活着哪些窗口、当前哪个窗口是激活的，
    /// 以及"窗口全关了要不要退出进程"这条策略。
    ///
    /// <para>
    /// <b>为什么挂在应用上</b>：与 <see cref="Displays"/> 同一条理由 ——
    /// "现在有哪些窗口"是<b>进程级事实</b>，不属于任何一个窗口，也不该是静态成员。
    /// 应用是进程里唯一天然单例的东西，所以位置就在这里：
    /// <c>MxuiApplication.SharedApplication.Windows</c>。
    /// </para>
    ///
    /// <para>
    /// <b>永远非 <c>null</c></b>：从应用构造起就存在（同 <see cref="Displays"/> 的兜底规则），
    /// "还没 Build()" 只表现为登记册为空，而不是调用点上的 <c>NullReferenceException</c>。
    /// 判断"本平台支不支持多窗口"请查
    /// <see cref="IWindowManager.IsMultiWindowSupported"/>，
    /// 不要靠"册子里只有一项"去猜。
    /// </para>
    ///
    /// <para>
    /// <b>登记是自动的</b>：<c>window.Show()</c> 时进册、关闭时出册，应用不需要手动登记 ——
    /// 详情与理由见 <see cref="IWindowManager"/> 的类注释。
    /// </para>
    /// </summary>
    IWindowManager Windows { get; }

    /// <summary>
    /// 窗口全部关闭时的自动退出策略。默认 <see cref="AppExitMode.OnMainWindowClosed"/>
    /// （主窗口关闭即收尾）。
    ///
    /// <para>
    /// 想改成"活到最后一个窗口关闭"（常驻挂件等）或"永不自动退出"（托盘应用）
    /// 就改写这个属性。取值随时可改 —— 判定发生在"窗口关闭之后"那一刻，读的是当时的值。
    /// 各取值的适用场景与取舍见 <see cref="AppExitMode"/>。
    /// </para>
    /// </summary>
    AppExitMode ExitMode { get; set; }

    /// <summary>请求退出，忽略关闭取消。后台线程提交请求后立即返回，界面线程当场关闭窗口。</summary>
    void Shutdown();

    /// <summary>在界面线程请求退出。窗口拒绝关闭或消息循环尚未就绪时返回 false。</summary>
    bool TryShutdown();

    //bool Run();

    Task<bool> RunAsync();
}
