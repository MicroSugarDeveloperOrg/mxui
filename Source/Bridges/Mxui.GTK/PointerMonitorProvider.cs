using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// GTK3 桥的全局指针监控：把"指针此刻在屏幕哪儿、按着什么键"接给 Core 的
/// <see cref="IMxuiApplication.PointerMonitor"/>。
///
/// <para>
/// 由应用启动时注册：<c>.UsePointerMonitor&lt;PointerMonitorProvider&gt;()</c>，之后从
/// <c>MxuiApplication.SharedApplication.PointerMonitor</c> 取用。
/// </para>
///
/// <para>
/// <b>本桥曾经报 <see cref="PointerMonitorMode.None"/>，现在报
/// <see cref="PointerMonitorMode.Poll"/></b>。变的不是平台，是<b>拿法</b> ——
/// 卡住我们的从来不是 GDK 没有这个能力，而是 <b>旧版 GtkSharp 3.24.24.95 的绑定有缺陷</b>：
/// 所有 pointer-position 绑定的第一个 <c>out</c> 槽位都被写坏
/// （<c>Gdk.Window.GetPointer</c> / <c>GetDevicePosition</c> / <c>AtPointer</c>
/// 三条路给出随机大整数，而 y 正常），
/// 更糟的 <c>Gdk.Device.GetPosition</c> 会让 GTK 内部状态损坏、随后在毫不相干的地方崩。
/// </para>
///
/// <para>
/// <b>解法是自己引 P/Invoke，把 GtkSharp 整个绕开</b> ——
/// 全程只传裸指针 + 两个 <c>out int</c>，<b>从不还原托管 GObject</b>。
/// 完整取证与原理见 <see cref="Gtk3PointerInterop"/> 的类注释。
/// </para>
///
/// <para>
/// <b><see cref="Mode"/> 不是常量，两个尺度都会变</b>：
/// <list type="bullet">
/// <item><b>跨会话</b>：Wayland 会话下报 <see cref="PointerMonitorMode.None"/> ——
/// Wayland 协议刻意不给客户端"窗口外的指针位置"，这不是绑定问题，是硬墙；</item>
/// <item><b>同一会话内</b>：工具包起来之前报 <c>None</c>、之后报 <c>Poll</c>（单向）。
/// 那时 <c>display</c> 还没打开，读不到是事实。</item>
/// </list>
/// 所以消费方<b>不要"读一次就存起来长期用"</b>，需要时再读。
/// </para>
///
/// <para>
/// <b>用 <c>GLib.Timeout</c> 而不是 <c>System.Timers.Timer</c></b> ——
/// 与 WinForms 那份<b>刻意不同</b>：
/// <b>GDK 不是线程安全的</b>，从线程池线程碰 GDK 是自找麻烦。
/// <c>GLib.Timeout</c> 的回调跑在 GLib 主循环上（即 UI 线程），这才是 GTK 的正确姿势。
/// <b>代价</b>：本桥的 <see cref="Changed"/> 落在 <b>UI 线程</b>上 ——
/// 消费方仍应按契约写的"可能来自任意线程"来写代码，但在 GTK3 上它是白拿的好处。
/// </para>
///
/// <para>
/// <b>⚠️ 一条被实机推翻的旧注释（2026-09-28 更正）</b>：这里原先写着
/// "WinUI 与 macOS 那两份的底层查询是线程安全的，随便哪个线程调都行" ——
/// 对 WinUI 成立（<c>GetCursorPos</c> / <c>GetAsyncKeyState</c> 是线程无关的 Win32 调用），
/// 对 macOS <b>不成立</b>：AppKit 的三个 <c>NSEvent</c> 静态读数
/// （<c>CurrentMouseLocation</c> / <c>CurrentPressedMouseButtons</c> / <c>CurrentModifierFlags</c>）
/// <b>全部要求主线程</b>，绑定给三者逐个挂了 <c>NSApplication.EnsureUIThread()</c>，
/// 从非主线程访问一律抛 <c>AppKitThreadAccessException</c>。
/// 那份桥因此也已改成"定时器只投递到主队列、采样在主线程上"。
/// </para>
///
/// <para>
/// 留下的教训值得记住：<b>别按"看起来像不像 UI 操作"来判断线程约束，要去读绑定/文档</b>。
/// 这两个读数既没碰视图层级、也不需要实例，看着完全无害 ——
/// 但绑定仍然要求主线程，而失败又是静默的（<c>System.Timers.Timer</c> 会吞掉回调异常）。
/// </para>
/// </summary>
public sealed class PointerMonitorProvider : IPointerMonitorProvider
{
    /// <summary>采样间隔（毫秒）。33ms ≈ 30Hz —— 与其余三份同一档，理由见 WinForms 那份的注释。</summary>
    const int PollIntervalMs = 33;

    /// <summary>GLib 超时源 id。<c>0</c> 表示当前没在监控。</summary>
    uint _source;

    /// <summary>上一次上报过的快照。用来实现"只在真的变了的时候触发 Changed"。</summary>
    PointerState? _last;

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <summary>
    /// 本桥的能力档位 —— <b>按会话计算</b>，不是常量。
    /// X11 / Win32 / Quartz 会话下 <see cref="PointerMonitorMode.Poll"/>，
    /// Wayland 会话下 <see cref="PointerMonitorMode.None"/>（理由见类注释）。
    ///
    /// <para>
    /// <b>工具包起来之前也会报 <c>None</c></b>：那时读数链还走不通。
    /// 那是时序不是能力，且只会 <c>None → Poll</c> 单向变一次 ——
    /// 所以这个属性<b>每次需要时都该重读</b>，别缓存。
    /// </para>
    /// </summary>
    public PointerMonitorMode Mode
        => Gtk3PointerInterop.IsAvailable ? PointerMonitorMode.Poll : PointerMonitorMode.None;

    /// <inheritdoc />
    public event EventHandler<PointerStateChangedEventArgs>? Changed;

    /// <summary>
    /// 读<b>此刻</b>的全局指针状态（屏幕坐标 + 当前按键 + 修饰键）。
    ///
    /// <para>
    /// 读不到就返回 <c>null</c> —— <b>绝不用 (0,0) 冒充一次成功</b>。
    /// 这正是本桥当初报 <c>None</c> 而不是"尽力而为"的同一条理由：
    /// 静默污染所有依赖屏幕坐标的逻辑，比崩溃更难排查。
    /// </para>
    ///
    /// <para>
    /// <b>可能被非 UI 线程调用</b>（应用随时可能问一次），所以这里会先判线程归属：
    /// 不在 UI 线程就把查询封送到 UI 线程再取回结果（GDK 不是线程安全的）。
    /// </para>
    ///
    /// <para>
    /// <see cref="PointerState.Source"/> 刻意不填 —— 由 Core 的
    /// <c>PointerMonitorService</c> 按通道统一盖戳。
    /// </para>
    /// </summary>
    public PointerState? Poll()
    {
        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;

        // 已在 UI 线程（或应用没接调度器）就直接读 —— 后者由调用方负责线程，契约本来也这么写。
        if (dispatcher is null || !dispatcher.IsInvokeRequired) return PollCore();

        // 跨线程：封送到 UI 线程再取回结果。
        // 阻塞是刻意的 —— Poll 的契约是"同步给出此刻的读数"，没有异步版本可给。
        return dispatcher.InvokeAsync(PollCore).GetAwaiter().GetResult();
    }

    /// <summary>
    /// 真正的读数。<b>必须在 UI 线程上跑</b>（两条调用路径都已保证）。
    /// </summary>
    PointerState? PollCore()
    {
        if (!Gtk3PointerInterop.IsAvailable) return null;
        if (!Gtk3PointerInterop.TryGetPosition(out var x, out var y)) return null;

        // 按键态是"锦上添花"：读不到也照样交出位置，但如实报 None
        // （ModifierKeys 的契约就是"平台分不出时报 None，不猜"）。
        var buttons = MouseButton.None;
        var modifiers = ModifierKeys.None;
        if (Gtk3PointerInterop.TryGetState(out var mask))
        {
            buttons = MapButtons(mask);
            // 复用键盘那条路径的同一份映射：同一个物理键在两条通道上必须报同一个 ModifierKeys。
            modifiers = GtkKeyMap.ToModifiers((Native.Gdk.ModifierType)mask);
        }

        return new PointerState
        {
            X = x,
            Y = y,
            Buttons = buttons,
            Modifiers = modifiers,
            DeviceType = PointerDeviceType.Mouse,
        };
    }

    /// <summary>
    /// 查某个按钮此刻是否按着 —— 直接对 GDK 的 <b>mask 位域</b>按位判断。
    ///
    /// <para>
    /// <b>刻意不走 <see cref="MapButtons"/></b>：那个函数把多键同时按下
    /// 按优先级塌成一个代表值（见它的注释），拿塌过的结果去答"右键按着没"
    /// 会在左右键同时按下时给出错误的 <c>false</c>。
    /// mask 本身就是完整位域，逐个位单独判断才是准确的答法 ——
    /// 这正是 <see cref="IPointerMonitorProvider.IsPointerDown"/> 存在的理由。
    /// </para>
    ///
    /// <para>
    /// <b>GDK 的位序与 Win32 的虚拟键号不同</b>（踩过一次的那种坑）：
    /// <c>GDK_BUTTON2_MASK</c> 是<b>中键</b>、<c>GDK_BUTTON3_MASK</c> 是<b>右键</b>，
    /// 而 Win32 的 <c>VK_RBUTTON</c>=0x02 / <c>VK_MBUTTON</c>=0x04 正好相反。
    /// 这里用的是 <c>Gtk3PointerInterop.Button1/2/3Mask</c> 常量，别手写位移。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>覆盖面继承 <see cref="Poll"/> 的限界</b>：Win32 后端下这份 mask 来自
    /// <c>GetKeyboardState</c>（线程消息队列级，<b>不是全局的</b>）——
    /// 只对本进程自己窗口内的按下有效。X11 后端下才是全局的。
    /// 位置读数不受此限（那个走 <c>GetCursorPos</c>，是全局的）。
    /// </para>
    ///
    /// <para>
    /// <b>X1 / X2 答不出来</b>：GDK mask 里 <c>BUTTON4/5</c> 是<b>滚轮方向</b>而不是侧键，
    /// 侧键在 GDK 里没有对应的 mask 位。所以这里对 X1/X2 恒 <c>false</c> ——
    /// 与 <see cref="MapButtons"/> 覆盖的范围一致（那边也到中键为止）。
    /// </para>
    /// </summary>
    public bool IsPointerDown(MouseButton button)
    {
        // 与 Poll 同一条线程纪律：GDK 查询必须在 UI 线程上做。
        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;
        if (dispatcher is null || !dispatcher.IsInvokeRequired) return IsPointerDownCore(button);

        return dispatcher.InvokeAsync(() => IsPointerDownCore(button)).GetAwaiter().GetResult();
    }

    /// <summary>
    /// 真正的读数。<b>必须在 UI 线程上跑</b>（两条调用路径都已保证）。
    /// 读不到 mask 时返回 <c>false</c>（不抛）—— 与 <see cref="PollCore"/> 的
    /// "按键态是锦上添花、读不到照样交位置"同一姿态。
    /// </summary>
    static bool IsPointerDownCore(MouseButton button)
    {
        if (!Gtk3PointerInterop.TryGetState(out var mask)) return false;

        return button switch
        {
            MouseButton.Left => (mask & Gtk3PointerInterop.Button1Mask) != 0,
            MouseButton.Middle => (mask & Gtk3PointerInterop.Button2Mask) != 0,
            MouseButton.Right => (mask & Gtk3PointerInterop.Button3Mask) != 0,
            // X1/X2：GDK mask 里没有这两位。None：不是"一个按钮"。
            // 两者都恒 false，契约要求不抛。
            _ => false,
        };
    }

    /// <inheritdoc />
    public void StartWatching() => RunOnUiThread(StartWatchingCore);

    /// <inheritdoc />
    public void StopWatching() => RunOnUiThread(StopWatchingCore);

    void StartWatchingCore()
    {
        if (_source != 0) return;

        // 清掉比较基准：这次的第一份快照必须被当成"变了"报出去。
        _last = null;

        var source = Native.MainLoop.Timeout(PollIntervalMs, OnTick);

        // 注册不上（理论上不会）就停在"没在监控"，**不抛** ——
        // Core 是在应用订阅 Changed 时顺手调 StartWatching 的，
        // 那里抛出去等于让一句 `Changed += ...` 莫名其妙地炸，
        // 而本接口的契约明确禁止那样。能力问题由 Mode 回答，不靠异常。
        if (source != 0) _source = source;
    }

    void StopWatchingCore()
    {
        var source = _source;
        if (source == 0) return;

        _source = 0;
        Native.MainLoop.Remove(source);

        // 与 StartWatching 对称：清掉基准，下次开监控时第一份快照必定上报。
        _last = null;
    }

    /// <summary>GLib 超时回调 —— 跑在 UI 线程上。返回 <c>true</c> 表示继续下一次。</summary>
    bool OnTick()
    {
        // 记下本拍属于哪个源：StopWatching（甚至 StartWatching）可能在下面的
        // Changed 处理器里被调用，返回 true 会让一个已被摘掉的源继续跑。
        var source = _source;
        if (source == 0) return false;

        var state = PollCore();

        // 读不到不是"停了"（可能只是 GTK 还没起好）—— 等下一拍，不停表。
        if (state is null) return _source == source;

        // PointerState 是 record ⇒ == 是值相等。指针静止时恒为 true，不发事件 ——
        // 30Hz 的采样里绝大多数帧什么都没变，把"采样到了"当成"变了"就是一条噪音流。
        if (state != _last)
        {
            _last = state;
            Changed?.Invoke(this, new PointerStateChangedEventArgs(state));
        }

        return _source == source;
    }

    /// <summary>
    /// 把动作封送到 UI 线程。GTK / GDK 的调用有线程归属，
    /// 而 Core 并不保证从哪个线程调进来（订阅 <see cref="Changed"/> 可能发生在任何线程）。
    /// </summary>
    static void RunOnUiThread(Action action)
    {
        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;
        if (dispatcher is null || !dispatcher.IsInvokeRequired) action();
        else dispatcher.Invoke(action);
    }

    /// <summary>
    /// GDK 按钮位 → Mxui 的 <see cref="MouseButton"/>（单值，按优先级取一个代表）。
    /// </summary>
    /// <remarks>
    /// 优先级与 WinForms / WinUI 两份保持一致：左 &gt; 右 &gt; 中。
    /// <para>
    /// <b>X1 / X2 在 GTK3 上恒不上报</b>：<c>GdkModifierType</c> 的按钮位只到
    /// <c>GDK_BUTTON5_MASK</c>，按钮 8/9（即 X1/X2）没有对应的位 ——
    /// 是"平台表达不了"，不是漏了。
    /// </para>
    /// </remarks>
    static MouseButton MapButtons(int mask)
    {
        if ((mask & Gtk3PointerInterop.Button1Mask) != 0) return MouseButton.Left;
        if ((mask & Gtk3PointerInterop.Button3Mask) != 0) return MouseButton.Right;
        if ((mask & Gtk3PointerInterop.Button2Mask) != 0) return MouseButton.Middle;
        return MouseButton.None;
    }
}
