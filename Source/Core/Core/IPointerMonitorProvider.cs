using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// 平台侧的<b>全局指针监控</b>服务：把"指针此刻在整个系统里哪儿、按着什么键，
/// 以及它什么时候变了"翻译给应用。
///
/// <para>
/// <b>为什么需要这个接口</b>：与 <see cref="ISystemThemeProvider"/> / <see cref="IDisplayProvider"/>
/// 同一条理由 —— 指针的全局状态是<b>操作系统自身的事实</b>，与有没有窗口、窗口在哪儿都无关，
/// 硬挂在某个虚拟视图上会把"概念归属"和"实现通道"搅在一起
///（这正是它取代的旧 <c>IPointerPoller</c> 的毛病：能力挂在 <c>PanelHandler</c> 上，
/// 于是"读全局事实"要先找一个视图借道）。
/// 所以走同一类"平台服务"通道：桥接层实现本接口，由应用在
/// <c>ApplicationBuilder</c> 上注册（<c>UsePointerMonitor</c>），
/// <c>Build()</c> 时挂到 <see cref="IMxuiApplication.PointerMonitor"/> 上。
/// </para>
///
/// <para>
/// <b>本接口是双向契约</b>（读文档时先认清自己在哪一侧）：
/// <list type="bullet">
/// <item><b>桥接层实现它</b>：声明本平台用哪种机制（<see cref="Mode"/>），
/// 提供按需读数（<see cref="Poll"/>）与持续上报（<see cref="Changed"/>），
/// 并接受 Core 对监听器生命周期的调度（<see cref="StartWatching"/> / <see cref="StopWatching"/>）。</item>
/// <item><b>应用消费它</b>：从 <c>MxuiApplication.SharedApplication.PointerMonitor</c>
/// 拿到实例，查询、订阅 <see cref="Changed"/>。<b>订阅事件时 Core 会自动开始监控</b>；
/// 想在没有订阅者的情况下也持续监控（例如只为 <see cref="Poll"/> 服务），
/// 显式调一次 <see cref="StartWatching"/> —— 这就是"应用显式opt-in"那条路。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>与 <see cref="PointerSource.Event"/> 那条通道互不替代</b>：
/// 本接口只覆盖"跨应用、屏幕坐标"这一半；应用窗口内的<b>视图本地坐标</b>
/// 仍由平台桥在派发指针事件时转发（<see cref="PointerStateService.UpdateFromPointerEvent"/>），
/// 不经过这里。两边各答一半，<see cref="PointerStateService.Current"/> 负责合成。
/// </para>
///
/// <para>
/// <b>不许抛</b>：<see cref="Poll"/> 在"本平台读不出来"时返回 <c>null</c> ——
/// 那是正常的能力分支，不是故障。Core 侧<b>不会</b>替实现者兜异常。
/// </para>
/// </summary>
public interface IPointerMonitorProvider
{
    /// <summary>
    /// 本平台桥是否提供了监控实现。
    ///
    /// <para>
    /// <b>桥接层的实现恒为 <c>true</c></b>（你都实现这个接口了）—— 与
    /// <see cref="ISystemThemeProvider.IsSupported"/> 逐字同义。这个位由 Core 的兜底实现报
    /// <c>false</c>，用来区分<b>①忘了写 <c>UsePointerMonitor</c></b> 与
    /// <b>②本平台做不到</b>（后者是 <c>IsSupported = true</c> 且
    /// <see cref="Mode"/> 为 <see cref="PointerMonitorMode.None"/>）。
    /// 两种"没接上"都表现为 <see cref="Poll"/> 返回 <c>null</c> 且
    /// <see cref="Changed"/> 永不触发，不要靠 <c>null</c> 去猜原因。
    /// </para>
    /// </summary>
    bool IsSupported { get; }

    /// <summary>
    /// 本平台实际采用的监控机制。<see cref="PointerMonitorMode.None"/> = 做不到，降级为
    /// "仅应用窗口内"。
    ///
    /// <para>
    /// <b>这一位回答的是"能做到哪一档"</b>，与 <see cref="IsSupported"/> 的"注册了没"正交。
    /// 做不到的平台照样注册一个 <see cref="PointerMonitorMode.None"/> 的实现，
    /// 把"做不到"这件事<b>写出来</b>，而不是让应用去猜"没注册"和"平台不行"哪个是哪个。
    /// </para>
    /// </summary>
    PointerMonitorMode Mode { get; }

    /// <summary>
    /// 读<b>此刻</b>的全局指针状态。本平台读不出来时返回 <c>null</c>。
    ///
    /// <para>
    /// <b>每次调用都问平台，不缓存</b> —— 指针位置是瞬时事实，缓存就等于把过期值交给应用。
    /// 需要"变了就知道"订阅 <see cref="Changed"/>。
    /// </para>
    ///
    /// <para>
    /// <b>坐标空间是屏幕 / 视口坐标</b>（与任何视图无关），
    /// 而不是视图本地坐标 —— 后者只有事件通道给得出。
    /// 返回的快照由 Core 盖上 <see cref="PointerSource.Poll"/> 的来源戳，
    /// 桥接层<b>不需要</b>自己填 <see cref="PointerState.Source"/>。
    /// </para>
    ///
    /// <para>
    /// 返回 <c>null</c> 表示<b>这一刻读不出来</b>（平台还没就绪、绑定缺陷、安全模型拦截等
    /// 能力分支），<b>不是</b>"指针在 (0,0) 且没按键"。要那个语义请自己写
    /// <c>?? new PointerState { ... }</c>，把收敛策略留在消费方，让"读不到"这个事实保持可见。
    /// </para>
    ///
    /// <para>
    /// <b>这是同步调用</b>：各桥的落地都是"读一个已经算好的值"（托管属性 / Win32 查询 / 缓存），
    /// 不会阻塞。Wasm 是唯一例外语义：浏览器没有同步读鼠标的 API，
    /// 所以它返回的是 document 级监听缓存的最近一份（<see cref="PointerMonitorMode.GlobalEvent"/> 的落地）。
    /// </para>
    /// </summary>
    PointerState? Poll();

    /// <summary>
    /// 查询<b>此刻</b> <paramref name="button"/> 是否按着 —— 与
    /// <see cref="IKeyboardProvider.IsKeyDown"/> 逐条同形，只是问的是鼠标按钮。
    ///
    /// <para>
    /// <b>为什么不能拿 <see cref="Poll"/> 的 <see cref="PointerState.Buttons"/> 推</b>
    /// （这是本方法必须存在的唯一理由，别在 Core 里"顺手"改回派生）：
    /// <see cref="PointerState.Buttons"/> 是<b>单值</b>，各桥在
    /// <c>MapButtons</c> 里都把"多键同时按下"按优先级<b>塌成一个代表值</b>
    /// （<c>Left &gt; Right &gt; Middle &gt; X1 &gt; X2</c>）。于是
    /// <c>Poll()?.Buttons == MouseButton.Right</c> 在<b>左右键同时按下</b>时返回
    /// <c>false</c> —— 这是<b>编造一个否</b>，与
    /// <see cref="PointerEventArgs"/> 那句"不用 0 或默认值冒充"的承诺相悖。
    /// </para>
    ///
    /// <para>
    /// 而精确答案是<b>拿得到的</b>：各桥手里本来就有一个真位域
    ///（WinForms <c>Control.MouseButtons</c> / Win32 <c>GetAsyncKeyState</c> /
    /// AppKit <c>CurrentPressedMouseButtons</c> / GDK mask / DOM <c>MouseEvent.buttons</c>），
    /// 是 <c>MapButtons</c> 那个"塌成单值"的动作把它丢掉的。
    /// 所以正确的修法是<b>让桥直接回答这个问题</b>，而不是让 Core 拿失真的字段去反推。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="Poll"/> 的分工</b>：<see cref="Poll"/> 给"整份快照"，
    /// 本方法给"一个按钮的是非"。想同时知道位置和某个键，用
    /// <see cref="Poll"/> 拿位置 + 本方法拿键，<b>不要</b>用
    /// <see cref="PointerState.Buttons"/> 去判断具体哪个键按着。
    /// </para>
    ///
    /// <para>
    /// <b>覆盖面继承 <see cref="Mode"/></b>：<see cref="PointerMonitorMode.None"/> 的平台恒
    /// <c>false</c>；GTK3/Win32 后端的按键态只在本进程自己的窗口内有效，
    /// 这条限制同样适用于本方法。
    /// </para>
    ///
    /// <para>
    /// <b>要不要先 <see cref="StartWatching"/></b>：<see cref="PointerMonitorMode.Poll"/>
    /// 模式的平台不必 —— 它每次都向 OS 现问。但
    /// <see cref="PointerMonitorMode.GlobalEvent"/> 模式（Wasm）只能读"监听器缓存的最近一份"，
    /// <b>没启动监控就恒 <c>false</c></b>。这是该模式的结构性事实（浏览器没有同步读鼠标的 API），
    /// 与 <see cref="Poll"/> 在那边同样需要监听器是同一件事。
    /// </para>
    ///
    /// <para>
    /// <b>不许抛</b>：<see cref="MouseButton.None"/> 不是"一个按钮"，问它恒得 <c>false</c>
    ///（不是异常 —— 见接口注释的"不许抛"）；平台问不出来也返回 <c>false</c>。
    /// <c>false</c> 的歧义（"没按" vs "查不到"）由 <see cref="IsSupported"/> 与
    /// <see cref="Mode"/> 区分，与 <see cref="IKeyboardProvider.IsKeyDown"/> 同一姿态。
    /// </para>
    /// </summary>
    /// <param name="button">要查询的按钮。传 <see cref="MouseButton.None"/> 恒得 <c>false</c>。</param>
    /// <returns>此刻按着为 <c>true</c>；没按、或本平台查不出来为 <c>false</c>。</returns>
    bool IsPointerDown(MouseButton button);

    /// <summary>
    /// 开始持续监控。由 Core 在<b>第一个订阅者出现</b>、或应用显式调用时触发，
    /// 同一时间<b>最多调一次</b>，成对调用 <see cref="StopWatching"/>。
    ///
    /// <para>
    /// <b>本平台做不到时，实现成空方法并保持 <see cref="Changed"/> 永不触发</b> ——
    /// 这是如实回答"做不到"（<see cref="PointerMonitorMode.None"/> 的那些桥正是如此）。
    /// 但<b>不要</b>抛异常：那会让应用订阅事件时莫名其妙地炸。
    /// </para>
    ///
    /// <para>
    /// <b>怎么实现由桥自己定</b>（见 <see cref="PointerMonitorMode"/>）：轮询模式在这里起定时器，
    /// 全局事件源模式在这里挂监听器。Core 只负责"什么时候该开始"。
    /// </para>
    /// </summary>
    void StartWatching();

    /// <summary>
    /// 停止监控并释放底层资源（Core 在最后一个订阅者退订、且应用没有显式
    /// <see cref="StartWatching"/> 时调用）。未开始监控时被调用也必须安全（幂等）。
    /// </summary>
    void StopWatching();

    /// <summary>
    /// 全局指针状态<b>发生变化</b>时触发，<see cref="PointerStateChangedEventArgs.State"/>
    /// 携带变化后的快照。
    ///
    /// <para>
    /// <b>只在真的变了的时候触发</b>：位置、按键、修饰键三者都没动就不发 ——
    /// 这条约定很重要，因为轮询模式每秒钟要采样几十次，
    /// 若把"采样到了"当成"变了"，应用会在鼠标静止时收到一条稳定的噪音流。
    /// 与 <see cref="ISystemThemeProvider.Changed"/> 的"真正变化时触发一次"是同一条立场。
    /// </para>
    ///
    /// <para>
    /// <b>这是进程级事件</b>，不是每个窗口一份 —— 与
    /// <see cref="ISystemThemeProvider.Changed"/> 同一条理由。
    /// </para>
    ///
    /// <para>
    /// <b>可能来自任意线程</b>（轮询定时器在线程池上跑），要动 UI 请走 <c>IMxuiDispatcher</c>。
    /// </para>
    ///
    /// <para>
    /// <b>平台的监听是有生命周期的</b>：第一个订阅者出现时才让桥接层开始监控，
    /// 最后一个订阅者退订时停掉 —— 没人订阅时不占系统资源。
    /// 订阅了就记得退订，否则平台的监控会一直挂着。
    /// </para>
    /// </summary>
    event EventHandler<PointerStateChangedEventArgs>? Changed;
}
