using MicroSugar.Mxui;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace SampleCore;

/// <summary>
/// 系统信息探测的实机验证载体：<b>屏幕信息</b> / <b>鼠标位置与按键状态</b> / <b>系统主题</b>。
///
/// <para>
/// <b>它验的是什么</b>：这几块能力全部挂在 <see cref="MxuiApplication.SharedApplication"/> 上
///（<see cref="IMxuiApplication.Displays"/> / <see cref="IMxuiApplication.PointerState"/> /
/// <see cref="IMxuiApplication.PointerMonitor"/> / <see cref="IMxuiApplication.SystemTheme"/>），
/// 属于<b>操作系统级</b>能力 —— 不走 handler 通道，而是由各平台宿主在启动时用
/// <c>UseDisplays&lt;T&gt;()</c> / <c>UsePointerMonitor&lt;T&gt;()</c> /
/// <c>UseSystemTheme&lt;T&gt;()</c> 显式注册。
/// 本窗口把每一条通路上的可观察点都摆出来，一轮运行就能看出：
/// <list type="number">
/// <item><b>本窗口所在的屏幕</b> —— <see cref="IWindow.GetCurrentDisplay"/> 返回
///       <see cref="Display"/>?，其 <see cref="Display.Bounds"/> / <see cref="Display.Density"/>
///       应随"把窗口从主屏拖到副屏"而变；驱动它刷新的是
///       <see cref="IWindow.CurrentDisplayChanged"/>（窗口级，见第 4 条）。</item>
/// <item><b>全部屏幕清单</b> —— <see cref="IDisplayProvider.GetAllDisplays"/> 应列出所有显示器；
///       单屏机器上长度为 1，移动端 / Wasm 也恒为 1（没有虚拟桌面概念）。</item>
/// <item><b>点查询</b> —— <see cref="IDisplayProvider.FromPoint"/> 给出"某个逻辑坐标落在哪块屏"；
///       传一个屏幕外的坐标应返回 <c>null</c>（不是抛异常）。</item>
/// <item><b>屏幕变化事件</b>（<b>两条独立通路，别混为一谈</b>）：
///       <list type="bullet">
///       <item><b>显示器配置变了</b>（插拔显示器 / 改分辨率 / 改缩放）→
///       <see cref="IDisplayProvider.Changed"/> 应触发，读数 +1。
///       这是<b>进程级</b>事件、<b>可能来自任意线程</b>。</item>
///       <item><b>本窗口换屏了</b>（把窗口拖到另一块屏）→
///       <see cref="IWindow.CurrentDisplayChanged"/> 应触发。
///       这是<b>窗口级</b>事件、保证在 UI 线程上。
///       ⚠️ 拖窗口跨屏<b>不会</b>让上一条触发 —— 显示器配置根本没变。</item>
///       </list></item>
/// <item><b>鼠标实时位置与按键</b>（<b>两条互补的通道</b>）——
///       下面那块"探测区"里每移动一次鼠标、每按一次键，两组读数都应刷新：
///       <list type="bullet">
///       <item><b>视图本地坐标</b> —— 来自指针事件通道（全平台可用），坐标相对探测区左上角。</item>
///       <item><b>屏幕坐标</b> —— 来自应用级全局监控（<see cref="IMxuiApplication.PointerMonitor"/>），
///       与任何视图无关，指针移出应用窗口后仍然有效。这一条<b>平台兑现程度不同</b>
///       （见第 7 条）。</item>
///       <item><b>命中测试</b> —— 上面两条报的都是<b>坐标</b>，这一条报的是<b>身份</b>：
///       那个坐标落在<b>哪个控件</b>上（<see cref="PointerHitTest"/> 算法 +
///       <see cref="IHitTest"/> 入口契约，2026-09 新增）。它把"屏幕坐标 → 窗口本地坐标
///       → 命中目标"串成一条链，是"拿到任意坐标、判断是不是点在某个元素上"的直接答案。
///       本页给两行：一行实时读数，一行三点自检（<b>自判 pass/fail</b>，
///       不靠人眼判断数字）。</item>
///       </list>
///       三者坐标系 / 语义都不同：前两条靠 <see cref="PointerState.Source"/> 区分坐标空间，
///       第三条与前两条是"坐标 vs 身份"的关系。</item>
/// <item><b>系统主题</b> —— <see cref="ISystemThemeProvider.GetCurrentTheme"/> 报出 Light / Dark；
///       在系统设置里切换深浅色，读数与"主题变化"计数应跟着变。</item>
/// <item><b>全局指针监控的"显式 opt-in"与降级</b> ——
///       <see cref="IMxuiApplication.PointerMonitor"/> 的 <c>IsSupported</c> 说明"宿主注册了没"、
///       <c>Mode</c> 说明"本平台能做到哪一档"（<c>None</c> / <c>Poll</c> / <c>GlobalEvent</c>）。
///       本页给了一颗"开始/停止持续监控"的按钮来演示
///       <see cref="IPointerMonitorProvider.StartWatching"/> / <c>StopWatching</c> ——
///       <b>持续监控是要应用主动开的</b>（订阅 <c>Changed</c> 也会自动开），
///       没开的时候"指针变化事件"那个计数一直是 0。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>三块能力为什么放在同一个窗口</b>：它们的"探针形态"是同构的 —— 都是
/// "读一次当前值 + 订阅一个变化事件 + 把两者显示出来"。
/// 而且三者共享同一个关键的调用纪律（见下一段）。合成一页比拆成三页更能体现这条纪律。
/// </para>
///
/// <para>
/// ⚠️ <b>调用纪律一：能力查询要等窗口装配到平台之后。</b>
/// 构造期 <c>Handler</c> 还没接上，<see cref="IWindow.GetCurrentDisplay"/> 会返回
/// <c>null</c> —— 那是"没接上"，不是"不支持"。所以本窗口把"刷新"做成显式动作，
/// 并在宿主 <c>Show()</c> 之后由 <see cref="RefreshAll"/> 首刷一次
///（与 <c>PopupWindow.RefreshSupportReadout</c> 同一条先例）。
/// 注意 <see cref="IMxuiApplication.Displays"/> / <see cref="IMxuiApplication.SystemTheme"/>
/// 是<b>应用级</b>服务，它们的存在不依赖本窗口的 Handler —— 即使不注册平台实现也不会抛，
/// 只是 <c>IsSupported == false</c>。
/// </para>
///
/// <para>
/// ⚠️ <b>调用纪律二：进程级事件可能来自任意线程。</b>
/// <see cref="IDisplayProvider.Changed"/> 与 <see cref="ISystemThemeProvider.Changed"/>
/// 都不保证在 UI 线程触发，所以回调里改按钮文字必须经
/// <see cref="IMxuiDispatcher.Invoke"/> 转回 UI 线程；否则在 WinUI / WinForms 上是
/// 跨线程访问控件，轻则丢更新、重则抛。指针事件（<c>PointerMoved</c> 等）则由平台
/// 在 UI 线程派发，<b>不需要</b>再转一次 —— 两类的差别是真实的，别一视同仁。
/// </para>
///
/// <para>
/// <b>降级行为</b>：不支持的平台各项读数如实报"不支持"或"（无）"，<b>绝不抛异常</b> ——
/// 缺键不映射是契约规定的正常分支。已知的天然缺口：
/// <list type="bullet">
/// <item><b>全局指针监控</b>：八桥<b>全部注册</b>了平台实现（所以
///       <c>PointerMonitor.IsSupported</c> 恒为 true），但能做到哪一档差别很大：
///       <b>WinForms / WinUI / macOS / GTK3</b> 是 <c>Poll</c>（轮询），
///       <b>Wasm</b> 是 <c>GlobalEvent</c>（页面内 document 级监听，浏览器沙箱之外不可达），
///       <b>GTK4 / Android / iOS</b> 是 <c>None</c>（做不到，逐平台理由见各桥的
///       <c>PointerMonitorProvider</c>）。报 <c>None</c> 时"屏幕坐标"那组读数会显示
///       "本平台不提供"，但"视图本地坐标"那组仍能用（事件通道全平台可用）。
///       ⚠️ <b>GTK3 的 <c>Mode</c> 是按会话算的</b>：X11 / Win32 / Quartz 会话报 <c>Poll</c>，
///       Wayland 会话报 <c>None</c> —— 同一个二进制给出不同答案是设计如此。</item>
/// <item><b>WorkArea</b>：<b>GTK4 / iOS / Android</b> 不可报（安全区是窗口属性，不是屏幕属性），
///       这时 <see cref="Display.HasWorkArea"/> 为 false、读数显示"不可报"。</item>
/// <item><b>悬停</b>：iOS 从不报 <see cref="PointerPhase.Entered"/>/<see cref="PointerPhase.Exited"/>。</item>
/// </list>
/// </para>
/// </summary>
public class SystemInfoWindow : Window
{
    // —— 读数控件（用 Button 当标签，与 MainWindow / TitleBarWindow / PopupWindow 同一条惯例）——
    //
    // ⚠️ 每一颗都必须显式给 Width：Core 量不出文字宽度
    //（View.MeasureOverride 默认"期望尺寸 = 用户设的 Width/Height"），
    // 不给 Width 的 Button 在 Stack 里会被摆成 0 宽、文字看不见。
    Button _currentDisplayReadout = null!;
    Button _allDisplaysReadout = null!;
    Button _fromPointReadout = null!;
    Button _displayEventReadout = null!;

    Button _localPointerReadout = null!;
    Button _screenPointerReadout = null!;
    Button _buttonsReadout = null!;
    Button _pointerDeviceReadout = null!;
    Button _monitorCapabilityReadout = null!;
    Button _monitorEventReadout = null!;

    /// <summary>
    /// <see cref="IPointerMonitorProvider.IsPointerDown"/> 的读数 —— <b>逐键查询</b>，
    /// 与上面那行"按键状态"（来自单值的 <see cref="PointerState.Buttons"/>）是两回事。
    /// 这一行能同时报出多个键按着，那一行不能。
    /// </summary>
    Button _buttonQueryReadout = null!;

    /// <summary>
    /// <see cref="PointerPosition.GetCurrentPosition"/> 的读数 ——
    /// 屏幕坐标换算成<b>探测区本地坐标</b>的结果（2026-09 新增的能力）。
    /// 与上面那行"视图本地坐标（事件通道）"同坐标空间，但来源不同：
    /// 那个只在指针<b>动</b>时来，这个<b>此刻</b>就问得出来。
    /// </summary>
    Button _viewLocalReadout = null!;

    /// <summary>
    /// <see cref="PointerHitTest"/> 的读数 —— 屏幕坐标换算成<b>窗口本地坐标</b>之后，
    /// 问"这个点落在哪个控件上"（2026-09 新增的能力）。
    ///
    /// <para>
    /// 与上面那行报<b>坐标</b>不同，本行报的是<b>身份</b>：命中的是哪一个视图。
    /// 这一条是"拿到任意坐标，判断是不是点在某个元素上"那个问题的直接答案
    ///（见 <see cref="PointerHitTest"/> 的类型注释）。
    /// </para>
    /// </summary>
    Button _hitTestReadout = null!;

    /// <summary>
    /// 命中测试的<b>三点自检</b>读数 —— 三个"已知答案"的定点，
    /// 验收时看这一行就够了（恒应为 3/3；出现 ✗ 就是算法或布局真的错了，
    /// 不是"平台差异"能解释的）。
    ///
    /// <para>
    /// <b>为什么要有这一行</b>：本页其它读数都是"报出数值、由人判断对错"，
    /// 而这一行是<b>自判</b>的 —— 它自己算出三个点的期望答案并逐一比对。
    /// 一个刚落地、还没被任何桥接线的能力，最需要的就是这种不依赖人眼的 pass/fail 信号。
    /// </para>
    /// </summary>
    Button _hitTestSelfCheckReadout = null!;

    /// <summary>探测区 —— <see cref="PointerPosition.GetCurrentPosition"/> 的查询目标（"当前控件"）。</summary>
    PointerProbeArea _probeArea = null!;

    /// <summary>持续监控的开关按钮 —— 用来演示显式 StartWatching / StopWatching。</summary>
    Button _watchingButton = null!;

    Button _themeReadout = null!;
    Button _themeEventReadout = null!;
    Button _themeSupportedReadout = null!;

    // 指针事件计数：进入 / 离开各计一次 —— "事件通道活着"的探针。
    int _enteredCount;
    int _exitedCount;

    // 变化事件计数：屏幕 / 主题 / 全局指针各计一次。
    int _displayChangedCount;
    int _themeChangedCount;
    int _pointerChangedCount;

    // 应用有没有显式开过持续监控（本页那颗开关按钮的状态）。
    // 订阅 Changed 也会让 Core 自动开始监控，但那是"订阅者驱动"的那条理由；
    // 这里记的是"应用显式要求"的那条 —— 两条理由在 Core 里是独立收敛的
    //（见 PointerMonitorService.SyncWatching）。
    bool _explicitWatching;

    // 指针事件的"最后位置"缓存：视图本地坐标。全局监控做不到（Mode = None）时，
    // "视图本地坐标"这组读数就靠它留住上一次的值 —— 否则一按"刷新"就把
    // 事件通道好不容易拿到的坐标抹成"（无）"，看着像事件也坏了。
    PointerState? _lastLocalState;

    public SystemInfoWindow()
    {
        Title = "系统信息探测（屏幕 / 鼠标 / 主题）";
        Width = 860;
        Height = 760;
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.CanResize;
        Background = Brushes.White;

        // 演示 ⑤（窗口级键盘路由）：按 A 改标题 —— 原先是键盘探针的判据，现已转正为常驻演示。
        // Wasm 按 A 后页面 <title> 区域应出现 KEY-A-OK；GTK 探针也拿它当"路由通了"的现场证据。
        KeyDown += (_, e) => { if (e.Key == Key.A) Title = "KEY-A-OK"; };

        var root = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 8,
            Padding = new Thickness(16),
            // 刻意不设 Background：让平台用自己的主题底色，本窗口要验的正是"主题"
            // 这件事本身，自己铺一层固定色会盖掉系统的观感。
        };

        root.Children.Add(SectionLabel("① 屏幕信息（Display / IDisplayProvider）"));

        _currentDisplayReadout = MakeReadout("本窗口所在屏幕：（等待刷新…）", 780);
        _allDisplaysReadout = MakeReadout("全部屏幕：（等待刷新…）", 780);
        _fromPointReadout = MakeReadout("点查询 FromPoint(100, 100)：（等待刷新…）", 780);
        _displayEventReadout = MakeReadout("屏幕变化事件：Changed 0", 780);
        root.Children.Add(_currentDisplayReadout);
        root.Children.Add(_allDisplaysReadout);
        root.Children.Add(_fromPointReadout);
        root.Children.Add(_displayEventReadout);

        root.Children.Add(SectionLabel("② 鼠标位置与按键状态（PointerState / PointerMonitor）"));

        // 探测区：一块会随鼠标变化的色板。它自己订阅指针事件，所以能拿到
        // **视图本地坐标**（相对本控件左上角）—— 这是全局监控给不了的东西。
        var probeArea = new PointerProbeArea(this)
        {
            Width = 780,
            Height = 120,
            Margin = new Thickness(0, 4, 0, 4),
        };
        root.Children.Add(probeArea);
        _probeArea = probeArea;

        _localPointerReadout = MakeReadout("视图本地坐标（事件通道）：（把鼠标移进上面的探测区）", 780);
        _screenPointerReadout = MakeReadout("屏幕坐标（全局监控）：（等待刷新…）", 780);
        _buttonsReadout = MakeReadout("按键状态：—", 780);
        _buttonQueryReadout = MakeReadout("逐键查询 IsPointerDown：（等待刷新…）", 780);
        _viewLocalReadout = MakeReadout("屏幕坐标→探测区本地坐标 GetCurrentPosition()：（等待刷新…）", 780);
        _hitTestReadout = MakeReadout("命中测试 HitTest(窗口本地)：（等待刷新…）", 780);
        _hitTestSelfCheckReadout = MakeReadout("命中自检：（等待刷新…）", 780);
        _pointerDeviceReadout = MakeReadout("指针设备 / 修饰键：（等待事件…）", 780);
        _monitorCapabilityReadout = MakeReadout("全局指针监控能力：（等待刷新…）", 780);
        _monitorEventReadout = MakeReadout("指针变化事件：Changed 0   显式监控=off", 780);
        root.Children.Add(_localPointerReadout);
        root.Children.Add(_screenPointerReadout);
        root.Children.Add(_buttonsReadout);
        root.Children.Add(_buttonQueryReadout);
        root.Children.Add(_viewLocalReadout);
        root.Children.Add(_hitTestReadout);
        root.Children.Add(_hitTestSelfCheckReadout);
        root.Children.Add(_pointerDeviceReadout);
        root.Children.Add(_monitorCapabilityReadout);
        root.Children.Add(_monitorEventReadout);

        // 持续监控的开关 —— 演示"应用显式 opt-in"那条路。
        //
        // 为什么需要这一颗：PointerMonitor 的持续监控有两条启动理由 ——
        //   ① 有人订阅了 Changed（Core 自动开）；
        //   ② 应用显式调 StartWatching()。
        // 本页把 ① 和 ② 都演出来：下面 SubscribePointerMonitorEvents() 走 ①，
        // 这颗按钮走 ②。注意 ② 单独成立 —— 即使一个订阅者都没有，
        // StartWatching() 之后 Changed 也会照常触发（本页确实订阅了，所以两者叠加）。
        // 停止监控要两条理由都撤掉才生效：先退订、再 StopWatching。
        _watchingButton = new Button
        {
            Content = "显式开始持续监控（StartWatching）",
            Width = 260,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 4, 0, 0),
        };
        _watchingButton.Click += (_, _) => ToggleWatching();
        root.Children.Add(_watchingButton);

        // 探测区自己会在指针事件里回调本窗口（见 PointerProbeArea.Handle），
        // 那条通路顺带驱动"屏幕坐标 / 按键"的刷新（见 OnProbePointerEvent 末尾），
        // 所以这里不需要额外的定时器接线 —— 全局监控那一路由 PointerMonitor 自己按间隔推。
        root.Children.Add(SectionLabel("③ 系统主题（ISystemThemeProvider）"));

        _themeSupportedReadout = MakeReadout("本平台主题探测能力：（等待刷新…）", 780);
        _themeReadout = MakeReadout("当前系统主题：（等待刷新…）", 780);
        _themeEventReadout = MakeReadout("主题变化事件：Changed 0", 780);
        root.Children.Add(_themeSupportedReadout);
        root.Children.Add(_themeReadout);
        root.Children.Add(_themeEventReadout);

        // 手动刷新一颗按钮 —— 三块能力都读"当前值"，一键全刷最省事。
        var refreshButton = new Button
        {
            Content = "立即刷新全部读数",
            Width = 200,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 8, 0, 0),
        };
        refreshButton.Click += (_, _) => RefreshAll();
        root.Children.Add(refreshButton);

        // 演示 ⑤（同上的第二个观察点）：按 A 把刷新按钮文字改成 KEY-A-OK。
        // Wasm 真机 / Playwright 抓 DOM 时看这个按钮的文字即可。
        KeyDown += (_, e) => { if (e.Key == Key.A) refreshButton.Content = "KEY-A-OK"; };

        root.Children.Add(new Button
        {
            Content =
                "验证要点：① 把窗口拖到另一块屏 → 第 1 行应跟着变；" +
                "② 鼠标移进探测区 → 本地坐标与屏幕坐标两组都动；" +
                "③ 在探测区按左右中键 → 按键读数跟着变；" +
                "④ 系统设置里切深浅色 → 主题读数与计数跟着变；" +
                "⑤ 按键盘 A → 刷新按钮文字变成 KEY-A-OK（窗口级键盘路由）；" +
                "⑥ 订阅即已自动开始监控：指针一动，指针变化事件计数就涨" +
                "（Mode=None 的平台除外）；点那颗开关再叠加一条“显式要求”",
            Width = 780,
            Height = 34,
            HorizontalAlignment = HorizontalAlignment.Left,
        });

        Content = root;

        SubscribeDisplayEvents();
        SubscribeThemeEvents();
        SubscribePointerMonitorEvents();

        // 首次刷新挂在 Shown 上 —— 平台在这一刻已经把窗口装配好了（Handler 已接上），
        // 构造期读不到的 GetCurrentDisplay() 到这里就可用了。
        //
        // 为什么不在构造末尾直接刷：那时 Handler 还没接上，
        // GetCurrentDisplay() 返回 null（"没接上"不是"不支持"）。
        //
        // 用 Shown 而不是让宿主显式调 RefreshAll()：本页没有"可选子桥"那种需要宿主探测的
        // 依赖，自己就能完成首刷，少一处宿主接线就少一处遗漏。
        Shown += (_, _) => RefreshAll();
    }

    /// <summary>
    /// 组装一行分区标题。仍然用 Button（框架还没有文字元素）——
    /// 给它一个固定高度、不订阅 Click，纯当"加粗的一段字"用。
    /// </summary>
    static Button SectionLabel(string text) => new()
    {
        Content = text,
        Width = 780,
        Height = 30,
        HorizontalAlignment = HorizontalAlignment.Left,
        Margin = new Thickness(0, 10, 0, 0),
    };

    /// <summary>
    /// 造一颗只作显示用的读数按钮。
    ///
    /// <para>
    /// <b>为什么必须给 Width</b>：见类注释与 <c>PopupWindow</c> 里同一条说明 ——
    /// Core 不从文字推尺寸。<paramref name="width"/> 取值略小于窗口内容宽（860 - 2×16 padding），
    /// 留一点余量免得贴边。
    /// </para>
    /// </summary>
    static Button MakeReadout(string initial, double width) => new()
    {
        Content = initial,
        Width = width,
        Height = 30,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    // ———————————————————————— ① 屏幕信息 ————————————————————————

    void SubscribeDisplayEvents()
    {
        // ① 系统显示配置变化（拔插显示器 / 改分辨率 / 改缩放）—— 进程级，应用上的一份。
        var displays = MxuiApplication.SharedApplication?.Displays;
        if (displays is not null)
        {
            displays.Changed += (_, e) =>
            {
                // ⚠️ 进程级事件，可能来自任意线程 —— 先转回 UI 线程再碰控件。
                DispatcherInvoke(() =>
                {
                    _displayChangedCount++;
                    _displayEventReadout.Content =
                        $"屏幕变化事件：Changed {_displayChangedCount}（最近：{e.Kind}"
                        + (string.IsNullOrEmpty(e.DisplayId) ? "" : $" / {e.DisplayId}") + "）";
                    // 屏幕一变，清单与当前屏都可能变，顺手全刷。
                    RefreshDisplayReadouts();
                });
            };
        }

        // ② 本窗口换屏（跨屏拖动）—— 窗口级，每个窗口各一份。
        //
        // ⚠️ 这两件事**必须分开订阅**，第 ① 个包不住第 ② 个：
        // 拖窗口跨屏时"显示器配置"根本没变，Displays.Changed 一次都不会来
        // （2026-09-20 实测：跨屏拖动后 Changed 仍是 0 次、而第 1 行读数停在旧屏）。
        //
        // Core 在位置变化时自动解析并比较，只在**真的换屏**时才报一次
        // （同一块屏内拖动不报），且保证在 UI 线程上 —— 所以这里不需要 DispatcherInvoke。
        CurrentDisplayChanged += (_, e) =>
        {
            _displayChangedCount++;
            _displayEventReadout.Content =
                $"屏幕变化事件：换屏 {_displayChangedCount}（{e.Previous.Id} → {e.Display.Id}）";
            RefreshDisplayReadouts();
        };
    }

    void RefreshDisplayReadouts()
    {
        // —— 本窗口所在屏幕 ——
        //
        // GetCurrentDisplay() 在 Handler 没接上时返回 null（不抛）——
        // 所以构造期读到的 null 要显示成"尚未装配"，而不是当成"不支持"。
        var current = GetCurrentDisplay();
        _currentDisplayReadout.Content = current is null
            ? "本窗口所在屏幕：（尚未装配 / 本平台不报）"
            : $"本窗口所在屏幕：{Describe(current)}";

        // —— 全部屏幕清单 ——
        var displays = MxuiApplication.SharedApplication?.Displays;
        if (displays is null || !displays.IsSupported)
        {
            // IsSupported == false 表示宿主没注册平台实现（没调 UseDisplays<T>）。
            // 这时 GetAllDisplays 返回空列表（不抛），如实报出来。
            _allDisplaysReadout.Content = "全部屏幕：本平台未注册显示服务（UseDisplays<T> 没接）";
            _fromPointReadout.Content = "点查询 FromPoint(100, 100)：（显示服务未注册，不可查）";
            return;
        }

        var all = displays.GetAllDisplays();
        _allDisplaysReadout.Content = all.Count == 0
            ? "全部屏幕：（空列表 —— 服务已注册但枚举不到）"
            : $"全部屏幕：{all.Count} 块 → " + string.Join(" | ", all.Select(Describe));

        // —— 点查询 ——
        //
        // FromPoint 给出"逻辑坐标落在哪块屏"。屏幕外坐标返回 null 是契约行为，不是故障。
        var hit = displays.FromPoint(100, 100);
        _fromPointReadout.Content = hit is null
            ? "点查询 FromPoint(100, 100)：null（该点不在任何屏幕内）"
            : $"点查询 FromPoint(100, 100)：{Describe(hit)}";
    }

    /// <summary>
    /// 把一块 <see cref="Display"/> 压成一行可读文字。
    ///
    /// <para>
    /// <b>为什么显式判 <see cref="Display.HasWorkArea"/></b>：<see cref="Display.WorkArea"/>
    /// 在 GTK4 / iOS / Android 上不可报（null）。这时显示 Bounds 是诚实的，
    /// 硬报一个等于 Bounds 的"工作区"会掩盖平台差异 ——
    ///（<see cref="Display.EffectiveWorkArea"/> 就是那个"兜底成 Bounds"的便捷属性，
    /// 读数这里刻意不用它，为的就是把"不可报"这件事显出来）。
    /// </para>
    /// </summary>
    static string Describe(Display d)
    {
        var work = d.HasWorkArea
            ? $"{Fmt(d.WorkArea!.Value.Width)}×{Fmt(d.WorkArea!.Value.Height)}"
            : "不可报";
        var name = string.IsNullOrEmpty(d.Name) ? "" : $" \"{d.Name}\"";
        return $"[{d.Id}{(d.IsPrimary ? "·主" : "")}{name}] "
             + $"边界 {Fmt(d.Bounds.Width)}×{Fmt(d.Bounds.Height)} @({Fmt(d.Bounds.X)},{Fmt(d.Bounds.Y)}) "
             + $"密度 {d.Density:0.##} 工作区 {work}";
    }

    static string Fmt(double v) => v.ToString("0.##");

    // ———————————————————————— ② 鼠标位置与按键 ————————————————————————

    /// <summary>
    /// 读一次"当前全局指针状态"，并刷新屏幕坐标 / 按键两组读数。
    ///
    /// <para>
    /// <b>这条读数与事件通道是两回事</b>：事件只在指针<b>动</b>的时候来
    ///（且坐标是视图本地的），而"指针此刻在屏幕哪儿 + 按着什么键"是个
    /// <b>可随时问的当前值</b> —— 询问它的公开路径是
    /// <see cref="IPointerMonitorProvider.Poll"/>，走应用级的
    /// <see cref="IMxuiApplication.PointerMonitor"/>。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>与旧写法的对比</b>：以前要 <c>_probeArea.Handler as IPointerPoller</c> ——
    /// 读一个<b>操作系统级事实</b>得先借一个视图的 Handler 当入口。
    /// 那个能力接口已退役，现在是 <c>app.PointerMonitor.Poll()</c>，
    /// 与"读全局事实"这件事的归属终于对上了。
    /// </para>
    ///
    /// <para>
    /// <b>用什么驱动</b>：这里是一个轻量"泵" —— 每次指针事件到达时顺手读一次
    ///（<see cref="PointerProbeArea"/> 的回调里调本方法），再加上"立即刷新"按钮。
    /// <b>持续</b>刷新不靠这个泵，靠 <see cref="IPointerMonitorProvider.Changed"/>
    ///（见 <see cref="SubscribePointerMonitorEvents"/>）—— 本页不自己起定时器，
    /// 那是平台实现的事。
    /// </para>
    /// </summary>
    void RefreshPointerReadouts()
    {
        var app = MxuiApplication.SharedApplication;
        if (app is null) return;

        // 主动问一次"此刻"的全局指针状态。
        // ⚠️ Mode = None 的平台这里恒返回 null，服务不动 —— 下面读 Current 统一处理。
        app.PointerMonitor.Poll();

        RefreshMonitorCapabilityReadout(app);

        // ① 逐键查询：与下面那行"按键状态"（单值）是两回事，见方法注释。
        //    刻意放在 state is null 的早退之前 —— 它是独立的查询，不依赖 Poll() 有没有值。
        RefreshButtonQueryReadout(app);

        // ② 屏幕坐标 → 探测区本地坐标。同样不依赖上面那份快照。
        RefreshViewLocalReadout();

        // ③ 命中测试：屏幕坐标 → 窗口本地坐标 → "这个点落在谁身上"。
        //    与 ② 一样刻意放在 state is null 的早退之前 —— 它的自检那一半不需要指针状态。
        RefreshHitTestReadout();

        var state = app.PointerState.Current;

        if (state is null)
        {
            // 全局监控给不出值时，退回事件通道缓存的位置（视图本地坐标）——
            // 明确标注它是本地坐标，别和屏幕坐标混了。
            if (_lastLocalState is { } last)
            {
                var lx = last.X is { } lvx ? Fmt(lvx) : "?";
                var ly = last.Y is { } lvy ? Fmt(lvy) : "?";
                _screenPointerReadout.Content =
                    $"屏幕坐标（全局监控）：不可用；回显事件本地坐标 ({lx}, {ly})";
            }
            else
            {
                _screenPointerReadout.Content = "屏幕坐标（全局监控）：（尚无指针状态）";
            }
            return;
        }

        // Source 决定坐标空间：Poll 才是屏幕坐标；Event 是事件通道的视图本地坐标 ——
        // 两者坐标系不同，混着报会误导，所以这里显式区分。
        // ⚠️ 注意"哪一份更新"由 PointerStateService 按入站次序挑好了，本页只管解释结果。
        if (state.Source == PointerSource.Poll)
        {
            var x = state.X is { } sx ? Fmt(sx) : "?";
            var y = state.Y is { } sy ? Fmt(sy) : "?";
            _screenPointerReadout.Content = $"屏幕坐标（全局监控）：({x}, {y})   Source=Poll";
        }
        else
        {
            _screenPointerReadout.Content = "屏幕坐标（全局监控）：（当前只有事件通道快照，非屏幕坐标）";
        }

        _buttonsReadout.Content = $"按键状态：{DescribeButtons(state.Buttons)}";
    }

    /// <summary>
    /// 刷新"逐键查询"那一行 —— 演示 2026-09 新增的
    /// <see cref="IPointerMonitorProvider.IsPointerDown"/>。
    ///
    /// <para>
    /// <b>为什么要与上面那行"按键状态"并列显示</b>：那行读的是
    /// <see cref="PointerState.Buttons"/>，而它是<b>单值</b> ——
    /// 各桥的 <c>MapButtons</c> 把多键同时按下按优先级塌成一个代表值
    ///（<c>Left &gt; Right &gt; Middle &gt; X1 &gt; X2</c>）。
    /// 于是<b>按住左键再按右键</b>时，那行只会显示 Left，本行却会同时报出两个 <c>true</c>。
    /// 这就是 <c>IsPointerDown</c> 存在的全部理由，也是本页最能一眼看出来的对比。
    /// </para>
    ///
    /// <para>
    /// <b>读数怎么理解</b>：<c>Mode = None</c> 的桥（GTK4 / Android / iOS）恒 <c>false</c>；
    /// GTK3 在 Win32 会话下只对本进程窗口内的按下有效；
    /// Wasm 要先开监控（订阅或 <c>StartWatching</c>）才有缓存可读。
    /// 这些都不是"这一行坏了"，是平台如实降级。
    /// </para>
    /// </summary>
    void RefreshButtonQueryReadout(IMxuiApplication app)
    {
        var m = app.PointerMonitor;

        var left = m.IsPointerDown(MouseButton.Left);
        var right = m.IsPointerDown(MouseButton.Right);
        var middle = m.IsPointerDown(MouseButton.Middle);

        _buttonQueryReadout.Content =
            $"逐键查询 IsPointerDown：Left={left}  Right={right}  Middle={middle}" +
            $"   （Mode={m.Mode}；None 的桥恒 false）";
    }

    /// <summary>
    /// 刷新"屏幕坐标 → 探测区本地坐标"那一行 —— 演示 2026-09 新增的
    /// <see cref="PointerPosition.GetCurrentPosition"/>。
    ///
    /// <para>
    /// <b>与上面那行"视图本地坐标（事件通道）"的区别</b>：两者坐标空间相同，
    /// 但来源完全不同 —— 那行是平台在<b>指针移动时</b>派发事件顺手带来的，
    /// 指针不动就没有；本行是<b>此刻主动问</b>的，静止时也答得出来。
    /// 把鼠标停住不动、点"立即刷新全部读数"，本行会更新而那行不会 —— 这就是差别。
    /// </para>
    ///
    /// <para>
    /// <b>返回 <c>null</c> 是正常答案</b>，三种情形（见 <c>PointerPosition</c> 的注释）：
    /// ①本桥还没实现 <see cref="IScreenCoordinateMapper"/> —— 2026-09-21 之后
    /// <b>五个有真实坐标读数的桥全部实现</b>（WinForms / WinUI / macOS / GTK3 / Wasm），
    /// 所以这一条现在只剩"第三方桥没接"这一种可能；
    /// ②<see cref="PointerMonitorMode.None"/> 的桥根本没有屏幕坐标可换算
    /// （GTK4 / Android / iOS）；③这一刻读不到全局指针位置。
    /// </para>
    /// </summary>
    void RefreshViewLocalReadout()
    {
        var local = _probeArea.GetCurrentPosition();

        _viewLocalReadout.Content = local is { } p
            ? $"屏幕坐标→探测区本地坐标 GetCurrentPosition()：({Fmt(p.X)}, {Fmt(p.Y)})"
            : "屏幕坐标→探测区本地坐标 GetCurrentPosition()：null（本桥未实现 IScreenCoordinateMapper，或读不到全局指针）";
    }

    /// <summary>
    /// 刷新"命中测试"那两行 —— 演示 2026-09 新增的
    /// <see cref="PointerHitTest"/>（算法）与 <see cref="IHitTest"/>（入口契约）。
    ///
    /// <para>
    /// <b>与上面两行的分工</b>：那两行报的都是<b>坐标</b>（一个来自事件通道、
    /// 一个来自全局监控换算），本行报的是<b>身份</b> —— 那个坐标落在哪个控件上。
    /// 坐标 → 身份 这一步就是命中测试，也正是"一个表面承载多个逻辑控件"（自绘）时
    /// 平台替不了框架的那件事。
    /// </para>
    ///
    /// <para>
    /// <b>为什么拿窗口当 surface</b>：窗口的客户区就是"承载多个逻辑控件的那一个表面"。
    /// 注意 <see cref="Window"/> 自己<b>不是</b> <see cref="IPointerTarget"/>
    ///（只有 <c>PointerView</c> 一族才是），所以"点在客户区、却没被任何内容覆盖"
    /// 的正确答案是 <c>null</c> —— 那不是出错。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>坐标空间必须是窗口本地</b>：<c>HitTest</c> 要的是 surface 自己的本地坐标，
    /// 而 <see cref="PointerPosition.GetCurrentPosition"/> 回答的正是"指针在<b>这个视图</b>的哪儿"——
    /// 对窗口调它，拿到的就是窗口本地坐标。两个能力叠起来刚好接得上，
    /// 所以本行不需要另写任何换算。
    /// </para>
    /// </summary>
    void RefreshHitTestReadout()
    {
        // 复用 RefreshPointerReadouts 开头那次 Poll() 的结果，不再单独问一次平台。
        var state = MxuiApplication.SharedApplication?.PointerState.Current;

        if (state is not null && state.X is double sx && state.Y is double sy
            && this.ToLocal(sx, sy) is Point local)
        {
            // ⚠️ 这里写的是 `this.HitTest(...)`，解析到的是 PointerHitTest 上的**扩展方法** ——
            //    因为 View 把 IHitTest.HitTest 实现成了显式实现（见 .View.cs 的说明）。
            //    这正是那个"避免同名实例方法让解析随静态类型而变"的设计在起作用。
            var hit = this.HitTest(local.X, local.Y);
            _hitTestReadout.Content =
                $"命中测试 HitTest(窗口本地 ({Fmt(local.X)}, {Fmt(local.Y)}))：{DescribeTarget(hit)}";
        }
        else
        {
            // 与"探测区本地坐标"那行同因：Mode = None 的桥根本没有屏幕坐标，
            // 或本桥没实现 IScreenCoordinateMapper —— 换算不出本地坐标就没得测。
            _hitTestReadout.Content =
                "命中测试 HitTest(窗口本地)：换算不出窗口本地坐标（本桥无 IScreenCoordinateMapper，或读不到全局指针）";
        }

        // 自检那一半与指针状态无关 —— 三个定点任何时候都答得出来。
        _hitTestSelfCheckReadout.Content = RunHitTestSelfCheck();
    }

    /// <summary>
    /// 三个"已知答案"的定点自检，返回一行带 ✓/✗ 的结论。
    ///
    /// <para>
    /// 三个点分别覆盖算法的三条分支（都是"平台差异"解释不了的）：
    /// <list type="number">
    /// <item><b>探测区中心</b> → 应命中<b>探测区自己</b>。锁的是"叶子优先"，
    ///       以及"同级兄弟之间能分得开"。</item>
    /// <item><b>两颗相邻读数按钮之间那条缝的中点</b> → 应命中<b>内容容器</b>。
    ///       缝不属于任何子视图，于是轮到容器 —— <c>Panel</c> 一族本身就是
    ///       <see cref="IPointerTarget"/>，所以答案是容器而<b>不是</b> <c>null</c>。
    ///       这一条锁的是"容器自己也是指针目标"这个最容易误判的语义。</item>
    /// <item><b>内容矩形左上角再往外一格</b> → 应为 <c>null</c>。
    ///       该点不在内容占位里，而 <see cref="Window"/> 不是指针目标，
    ///       于是整条链返回 <c>null</c>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>第 3 条要如实说明</b>：本页 <c>Content</c>（那个 <c>Stack</c>）被摆成
    /// <b>铺满整个客户区</b>（见 <c>Window.ArrangeOverride</c>），所以客户区里
    /// <b>找不到</b>"没被内容覆盖的点" —— 想走到 <c>null</c> 那条分支，
    /// 只能故意把探针放到内容之外（越出客户区）。这是<b>越界探针</b>，
    /// 用来证明分支存在；常规用法由调用方保证点在表面内（见 <see cref="IHitTest"/>）。
    /// </para>
    /// </summary>
    string RunHitTestSelfCheck()
    {
        if (Content is not IView content)
            return "命中自检：（窗口还没有 Content，无处可测）";

        // 布局还没跑过时 LayoutRect 还是空矩形 —— 这时三个点会落在同一处，
        // 报"尚未布局"比报三个 ✗ 诚实（那是时序问题，不是算法问题）。
        var contentRect = content.LayoutRect;
        if (contentRect.Width <= 0d || contentRect.Height <= 0d)
            return "命中自检：（布局尚未完成，LayoutRect 仍是空矩形 —— 等 Shown 之后再刷）";

        // ① 叶子优先。
        var probeCenter = CenterInContent(contentRect, _probeArea);
        var ok1 = ReferenceEquals(this.HitTest(probeCenter.X, probeCenter.Y), _probeArea);

        // ② 容器回退：缝里不属于任何子视图，于是轮到容器自己。
        var gap = GapCenterInContent(contentRect, _localPointerReadout, _screenPointerReadout);
        var ok2 = ReferenceEquals(this.HitTest(gap.X, gap.Y), Content);

        // ③ Window 不是指针目标 —— 内容之外 ⇒ null。
        var ok3 = this.HitTest(contentRect.X - 1d, contentRect.Y - 1d) is null;

        var pass = (ok1 ? 1 : 0) + (ok2 ? 1 : 0) + (ok3 ? 1 : 0);
        return $"命中自检：探测区中心 {Mark(ok1)}  按钮间隙→容器 {Mark(ok2)}  "
             + $"内容外→null {Mark(ok3)}   通过 {pass}/3";
    }

    /// <summary>
    /// 某个子视图在<b>窗口本地坐标</b>里的中心点。
    ///
    /// <para>
    /// <b>为什么要手算</b>：<see cref="IView.LayoutRect"/> 是"相对<b>父容器</b>"的
    ///（见 <c>Rect</c> 的注释），所以子视图的窗口本地坐标 = 内容矩形原点 + 子视图矩形原点。
    /// 这正是命中测试内部下沉一层时做的那步减法 —— 这里独立算一遍，
    /// 才构成"自检"而不是"把算法复述一遍"。
    /// </para>
    /// </summary>
    static Point CenterInContent(Rect contentRect, IView child)
    {
        var r = child.LayoutRect;
        return new Point(
            contentRect.X + r.X + r.Width / 2d,
            contentRect.Y + r.Y + r.Height / 2d);
    }

    /// <summary>
    /// 两个<b>纵向相邻</b>子视图之间那条缝的中点（横向取上者的中心）。
    /// 缝宽由 <c>Stack.Spacing</c> 决定 —— 取中点即可，与具体数值无关。
    /// </summary>
    static Point GapCenterInContent(Rect contentRect, IView upper, IView lower)
    {
        var a = upper.LayoutRect;
        var b = lower.LayoutRect;
        var gapTop = a.Y + a.Height;
        var midY = gapTop + (b.Y - gapTop) / 2d;
        return new Point(contentRect.X + a.X + a.Width / 2d, contentRect.Y + midY);
    }

    /// <summary>
    /// 把命中结果翻成一行可读文字。
    ///
    /// <para>
    /// ⚠️ <b>必须用 <c>ReferenceEquals</c> 逐个比对，不能只看类型</b>：本页几乎每一颗
    /// 读数都是 <see cref="Button"/>，只看类型的话"点在探测区上"与"点在按钮上"
    /// 会报成同一个词 —— 而区分这两者恰恰就是命中测试的全部内容。
    /// 同理 <c>null</c> 不是"出错了"，它是"该点没落在任何指针目标上"的正确答案。
    /// </para>
    /// </summary>
    string DescribeTarget(IPointerTarget? hit)
    {
        if (hit is null) return "null（没落在任何指针目标上 —— 不是出错）";
        if (ReferenceEquals(hit, _probeArea)) return "探测区 PointerProbeArea";
        if (ReferenceEquals(hit, _watchingButton)) return "「开始 / 停止监控」按钮";
        if (ReferenceEquals(hit, Content)) return "内容容器 Stack（容器自己就是指针目标）";
        if (hit is Button) return "某颗读数 / 操作按钮（Button）";
        return hit.GetType().Name;
    }

    static string Mark(bool ok) => ok ? "✓" : "✗";

    /// <summary>
    /// 刷新"全局指针监控能力"那一行。
    ///
    /// <para>
    /// <b>为什么必须读两位，不能只读一位</b>：
    /// <see cref="IPointerMonitorProvider.IsSupported"/> 只说"宿主注册了平台实现没"，
    /// <see cref="IPointerMonitorProvider.Mode"/> 才说"注册了的话，本平台能做到哪一档"。
    /// 两者<b>正交</b> —— 现在八桥<b>全部</b>注册了实现（<c>IsSupported</c> 恒为 true），
    /// 差别全落在 <c>Mode</c> 上：WinForms / WinUI / macOS / GTK3 是 <c>Poll</c>、
    /// Wasm 是 <c>GlobalEvent</c>、GTK4 / Android / iOS 是 <c>None</c>。
    /// 旧版这里是个"三态"读数，靠"实现了接口没 / 拿得到值没"去猜 ——
    /// 那正是这次重构要消掉的模糊：现在平台自己把答案报出来。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b><c>Mode</c> 不保证是常量</b>：GTK3 按会话算（Wayland → <c>None</c>），
    /// 所以这里每次刷新都<b>重新读</b>，不缓存到字段里。
    /// </para>
    /// </summary>
    void RefreshMonitorCapabilityReadout(IMxuiApplication app)
    {
        var monitor = app.PointerMonitor;

        var modeText = monitor.Mode switch
        {
            PointerMonitorMode.Poll => "Poll（轮询模式：定时读全局指针态，不碰系统钩子）",
            PointerMonitorMode.GlobalEvent => "GlobalEvent（真全局事件源：document 级监听，仅页面内）",
            _ => "None（本平台做不到跨应用监控 —— GTK4 / Android / iOS 属此列；GTK3 仅 Wayland 会话）",
        };

        var supported = monitor.IsSupported
            ? "IsSupported = true（宿主已注册平台实现）"
            : "IsSupported = false（宿主没调 UsePointerMonitor<T>）";

        _monitorCapabilityReadout.Content = $"全局指针监控能力：{supported}；Mode = {modeText}";
    }

    /// <summary>
    /// 订阅全局指针监控的变化事件，并驱动"指针变化事件"计数与坐标刷新。
    ///
    /// <para>
    /// ⚠️ <b>订阅这一下本身就是"启动监控"</b>：Core 在第一个订阅者出现时会自动调
    /// <see cref="IPointerMonitorProvider.StartWatching"/>，最后一个退订时自动停 ——
    /// 应用不需要自己管这件事（见 <c>PointerMonitorService.SyncWatching</c>）。
    /// 只有"一个订阅者都没有、却仍要持续监控"时才需要显式 StartWatching ——
    /// 本页那颗开关按钮演的就是那条独立的路。
    /// </para>
    /// </summary>
    void SubscribePointerMonitorEvents()
    {
        var monitor = MxuiApplication.SharedApplication?.PointerMonitor;
        if (monitor is null) return;

        monitor.Changed += (_, e) =>
        {
            // 进程级事件、<b>可能来自任意线程</b>（轮询定时器在线程池上跑）——
            // 转回 UI 线程再动控件。与屏幕 / 主题两个事件同一条纪律。
            DispatcherInvoke(() =>
            {
                _pointerChangedCount++;
                var s = e.State;
                var x = s.X is { } sx ? Fmt(sx) : "?";
                var y = s.Y is { } sy ? Fmt(sy) : "?";
                RefreshMonitorEventReadout($"({x}, {y}) {DescribeButtons(s.Buttons)}");
                RefreshPointerReadouts();
            });
        };

        RefreshMonitorEventReadout(null);
    }

    void RefreshMonitorEventReadout(string? latest)
    {
        _monitorEventReadout.Content =
            $"指针变化事件：Changed {_pointerChangedCount}"
            + $"{(_explicitWatching ? "   显式监控=on" : "   显式监控=off")}"
            + (latest is null ? "" : $"   最新：{latest}");
    }

    /// <summary>
    /// 演示"应用显式 opt-in"：<see cref="IPointerMonitorProvider.StartWatching"/> /
    /// <see cref="IPointerMonitorProvider.StopWatching"/>。
    ///
    /// <para>
    /// ⚠️ <b>注意"停不下来"的那一半是有意的</b>：本页<b>已经订阅了</b> Changed
    ///（<see cref="SubscribePointerMonitorEvents"/>），而 Core 的判定是
    /// "有人在订阅 <b>或</b> 应用显式要求 ⇒ 监控"。
    /// 所以单点 <c>StopWatching()</c> 并不会真的停下 —— 订阅者那条理由还在。
    /// 这正是"显式要求"与"订阅者数量"在 Core 里被当成<b>两条独立理由</b>的体现
    ///（见 <c>PointerMonitorService._explicitWatching</c> 与 <c>SyncWatching</c>）。
    /// 本页刻意不退订，好让读者亲眼看到这个区别。
    /// </para>
    /// </summary>
    void ToggleWatching()
    {
        var monitor = MxuiApplication.SharedApplication?.PointerMonitor;
        if (monitor is null) return;

        _explicitWatching = !_explicitWatching;
        if (_explicitWatching) monitor.StartWatching();
        else monitor.StopWatching();

        _watchingButton.Content = _explicitWatching
            ? "撤销显式要求（StopWatching）"
            : "显式开始持续监控（StartWatching）";

        RefreshMonitorEventReadout(null);
        RefreshPointerReadouts();
    }

    /// <summary>
    /// 把 <see cref="MouseButton"/> 翻成中文名。
    ///
    /// <para>
    /// ⚠️ <see cref="MouseButton"/> 不是位标志（没有 <c>[Flags]</c>）——
    /// 它表示"本次上报的主键是哪一个"，<see cref="MouseButton.None"/> 表示
    /// "本次上报与按键无关"（如 Moved / Entered / Exited），
    /// <b>不是</b>"没有任何键按下"。所以这里逐值匹配，不做位运算 ——
    /// 拿它当位掩码会得出错误的读数。
    /// </para>
    /// </summary>
    static string DescribeButtons(MouseButton b) => b switch
    {
        MouseButton.None => "None（本次上报与按键无关）",
        MouseButton.Left => "Left（左键 / 主指 / 笔尖）",
        MouseButton.Right => "Right（右键 / 笔翻转态）",
        MouseButton.Middle => "Middle（中键）",
        MouseButton.X1 => "X1（扩展键 1）",
        MouseButton.X2 => "X2（扩展键 2）",
        _ => b.ToString(),
    };

    /// <summary>
    /// 指针<b>事件</b>到达时的回调（由探测区转发）—— 刷新"视图本地坐标"那组读数。
    ///
    /// <para>
    /// 指针事件由平台在 UI 线程派发，所以这里<b>不</b>需要
    /// <see cref="IMxuiDispatcher.Invoke"/>（与两个进程级事件相反，见类注释纪律二）。
    /// </para>
    /// </summary>
    internal void OnProbePointerEvent(PointerEventArgs e)
    {
        // 事件通道的坐标是**视图本地**的（Source=Event）。
        var x = e.X is { } ex ? Fmt(ex) : "?";
        var y = e.Y is { } ey ? Fmt(ey) : "?";
        _localPointerReadout.Content =
            $"视图本地坐标（事件通道）：({x}, {y})  Phase={e.Phase}  Delta=({FmtOrDash(e.DeltaX)},{FmtOrDash(e.DeltaY)})";

        // 缓存这次的位置，供"刷新"时回显（见 _lastLocalState 的说明）。
        _lastLocalState = new PointerState
        {
            X = e.X,
            Y = e.Y,
            Buttons = e.Button,
            Modifiers = e.Modifiers,
            DeviceType = e.Device,
            PointerId = e.PointerId,
            Source = PointerSource.Event,
        };

        // 设备 / 修饰键 / 按键：同样来自事件。
        var device = e.Device.ToString();
        var mods = e.Modifiers == ModifierKeys.None ? "无" : e.Modifiers.ToString();
        _pointerDeviceReadout.Content =
            $"指针设备 / 修饰键：{device} / {mods}   PointerId={e.PointerId?.ToString() ?? "-"}";

        // 事件里也带 Button —— 与"轮询的当前按键"互相印证。
        _buttonsReadout.Content = $"按键状态：{DescribeButtons(e.Button)}（事件）";

        // 进 / 离计数：悬停能力的探针（iOS 从不报这两者）。
        if (e.Phase == PointerPhase.Entered)
        {
            _enteredCount++;
            _pointerDeviceReadout.Content += $"   [Entered {_enteredCount}]";
        }
        else if (e.Phase == PointerPhase.Exited)
        {
            _exitedCount++;
            _pointerDeviceReadout.Content += $"   [Exited {_exitedCount}]";
        }

        // 事件到达即"顺手读一次全局状态"，让屏幕坐标那组也保持新鲜。
        RefreshPointerReadouts();
    }

    static string FmtOrDash(double? v) => v is { } d ? Fmt(d) : "-";

    // ———————————————————————— ③ 系统主题 ————————————————————————

    void SubscribeThemeEvents()
    {
        var theme = MxuiApplication.SharedApplication?.SystemTheme;
        if (theme is null) return;

        theme.Changed += (_, e) =>
        {
            // 同样是进程级事件、可能来自任意线程 —— 转回 UI 线程再动控件。
            DispatcherInvoke(() =>
            {
                _themeChangedCount++;
                _themeEventReadout.Content =
                    $"主题变化事件：Changed {_themeChangedCount}（新值：{e.NewTheme}）";
                RefreshThemeReadouts();
            });
        };
    }

    void RefreshThemeReadouts()
    {
        var theme = MxuiApplication.SharedApplication?.SystemTheme;
        if (theme is null)
        {
            _themeSupportedReadout.Content = "本平台主题探测能力：（取不到服务）";
            _themeReadout.Content = "当前系统主题：（取不到服务）";
            return;
        }

        _themeSupportedReadout.Content = $"本平台主题探测能力：IsSupported = {theme.IsSupported}"
            + (theme.IsSupported ? "" : "（宿主没调 UseSystemTheme<T>，或平台未实现）");

        // ⚠️ GetCurrentTheme 返回 null = "现在读不到"，**不是** Light。
        //    消费者写法是 ?? SystemTheme.Light；这里如实区分两者，便于诊断。
        var current = theme.GetCurrentTheme();
        _themeReadout.Content = current is null
            ? "当前系统主题：null（现在读不到 —— 读不到 ≠ Light）"
            : $"当前系统主题：{current}（{(current == SystemTheme.Dark ? "深色" : "浅色")}）"
              + $"   [本机 OS 偏好，未必等于本应用实际外观]";
    }

    // ———————————————————————— 公共刷新入口 ————————————————————————

    /// <summary>
    /// 刷新全部读数。
    ///
    /// <para>
    /// <b>宿主必须在 <c>Show()</c> 之后调用一次</b>：构造期 Handler 还没接上，
    /// <see cref="IWindow.GetCurrentDisplay"/> 读到的是 null（"没接上"不是"不支持"）。
    /// 这与 <c>PopupWindow.RefreshSupportReadout</c> 是同一条调用纪律。
    /// </para>
    /// </summary>
    public void RefreshAll()
    {
        RefreshDisplayReadouts();
        RefreshThemeReadouts();
        RefreshPointerReadouts();
    }

    /// <summary>
    /// 把一段改 UI 的动作转回 UI 线程执行。
    ///
    /// <para>
    /// <see cref="MxuiApplication.SharedApplication"/> 在极早期可能为 null（框架未初始化），
    /// 这时直接执行 —— 与 <c>Binding.cs</c> 里"纯 Core 场景回退直调"同一条先例。
    /// <see cref="IMxuiDispatcher.IsInvokeRequired"/> 为 false 时也直调，省一次排队。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>注意"直调短路"</b>：在 UI 线程上调用本方法等于立刻执行，<b>不会</b>推迟 ——
    /// 这是 <c>MxuiDispatcherBase</c> 的既定语义。需要"排到当前栈之后"时，
    /// 必须从其它线程发起（见构造里首刷那段注释）。
    /// </para>
    /// </summary>
    static void DispatcherInvoke(Action action)
    {
        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;
        if (dispatcher is null || !dispatcher.IsInvokeRequired)
        {
            action();
            return;
        }
        dispatcher.Invoke(action);
    }
}

/// <summary>
/// 指针探测区：一整块会随指针变化而改色的 <see cref="Panel"/>，
/// 并把指针事件转发给宿主窗口刷新读数。
///
/// <para>
/// <b>为什么用 <see cref="Panel"/> 而不是 <see cref="Button"/></b>：
/// <c>Panel : PointerView</c> 是最"干净"的 <see cref="IPointerTarget"/> ——
/// 它不吃点击、没有按钮语义，正适合当"一整块可悬停区域"。
/// 而且 <see cref="Panel"/> 有 <see cref="IView.Background"/> 可以随时改色，
/// 是本验证里最直观的"指针确实到了这里"的反馈。
/// </para>
///
/// <para>
/// <b>为什么需要它才能拿到"视图本地坐标"</b>：<see cref="PointerEventArgs.X"/> /
/// <see cref="PointerEventArgs.Y"/> 是相对<b>收到事件的这个视图</b>的坐标 ——
/// 所以必须有一个"本身就在内容树里、且自己订事件"的控件，
/// 才能把本地坐标读出来。窗口级没有"窗口本地指针坐标"的公开出口。
/// </para>
/// </summary>
internal sealed class PointerProbeArea : Panel
{
    readonly SystemInfoWindow _owner;

    public PointerProbeArea(SystemInfoWindow owner)
    {
        _owner = owner;
        // 初始色 —— 中性灰，任何主题下都看得见。
        Background = new SolidColorBrush(Color.FromArgb(255, 205, 214, 228));

        // Panel 是 PointerView 的子类，事件用 += 订阅。
        // 订阅者是本对象自己，生命周期与控件一致，不需要手动退订
        //（控件被回收时事件源也随之消失）。
        PointerMoved += (_, e) => Handle(e);
        PointerEntered += (_, e) => Handle(e);
        PointerExited += (_, e) => Handle(e);
        PointerPressed += (_, e) => Handle(e);
        PointerReleased += (_, e) => Handle(e);
        // 滚轮：移动端没有这个信号，桌面才有 —— 缺了就是"平台不报"，不是故障。
        PointerWheelChanged += (_, e) => Handle(e);
    }

    void Handle(PointerEventArgs e)
    {
        // 视觉反馈：按下的瞬间变深，松开恢复；悬停时偏蓝。
        // 这一层让"事件确实到了这个控件"变成肉眼可见的事实，
        // 而不必只信读数（读数也可能是在撒谎）。
        var pressed = e.Phase is PointerPhase.Pressed;
        var hover = e.Phase is not PointerPhase.Exited;
        Background = new SolidColorBrush(pressed
            ? Color.FromArgb(255, 90, 120, 170)
            : hover
                ? Color.FromArgb(255, 170, 196, 232)
                : Color.FromArgb(255, 205, 214, 228));

        _owner.OnProbePointerEvent(e);
    }
}
