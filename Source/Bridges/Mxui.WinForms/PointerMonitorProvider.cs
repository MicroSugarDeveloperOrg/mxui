using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// WinForms 桥的全局指针监控：把 Windows 的"指针此刻在屏幕哪儿、按着什么键"接给 Core 的
/// <see cref="IMxuiApplication.PointerMonitor"/>。
///
/// <para>
/// 由应用启动时注册：<c>.UsePointerMonitor&lt;PointerMonitorProvider&gt;()</c>，之后从
/// <c>MxuiApplication.SharedApplication.PointerMonitor</c> 取用。
/// <b>漏写这一句的后果是 <see cref="IPointerMonitorProvider.IsSupported"/> 为 <c>false</c>、
/// <see cref="Poll"/> 恒为 <c>null</c></b> —— 不会崩，但应用会以为这个平台监控不了指针。
/// </para>
///
/// <para>
/// <b>三条静态 API 的组合</b>（WinForms 没有"读当前指针状态"的单一入口）：
/// <list type="bullet">
/// <item><c>Cursor.Position</c> —— 屏幕坐标（像素，左上原点）</item>
/// <item><c>Control.MouseButtons</c> —— 位域（<c>MouseButtons</c> 枚举的按位或）</item>
/// <item><c>Control.ModifierKeys</c> —— 位域（<c>Keys</c> 枚举的按位或）</item>
/// </list>
/// 三者都是<b>进程级 / 屏幕级</b>读数，与有没有窗口、窗口在哪儿无关 ——
/// 这正是"跨应用"那层含义，也是它不该挂在某个视图 Handler 上的原因。
/// </para>
///
/// <para>
/// <b>为什么选 <see cref="PointerMonitorMode.Poll"/> 而不是真全局事件源</b>：
/// Windows 上要拿到"全局鼠标事件流"只有 <c>WH_MOUSE_LL</c> 低级钩子一条路
///（<c>SetWindowsHookEx</c>），而它<b>是杀软的重点关注对象</b> ——
/// 一个 UI 框架被 Defender 报成可疑行为，用户是没法自己分辨的。
/// 换来的是"指针在两次采样之间的移动可能被合并成一次跳变"，对一个
/// "显示指针位置 + 按键状态"的场景不构成损失。取舍写在这里，改起来才有依据。
/// </para>
///
/// <para>
/// <b>用 <c>System.Windows.Forms.Timer</c> 而不是 <c>System.Timers.Timer</c></b>：
/// 前者把 Tick 排到 UI 线程的消息泵上，于是 <see cref="Changed"/> 落在 UI 线程 ——
/// WinForms 应用本来就有消息泵，白拿一个"订阅方不用自己 marshal"的好处。
/// 另两个 Windows / macOS 桥没有这个便利，它们的 <c>Changed</c> 会在线程池线程上，
/// 所以契约层面统一写成"可能来自任意线程"（消费方按最坏情况写代码总不会错）。
/// </para>
/// </summary>
public sealed class PointerMonitorProvider : IPointerMonitorProvider
{
    /// <summary>
    /// 采样间隔（毫秒）。33ms ≈ 30Hz。
    ///
    /// <para>
    /// <b>为什么不是 16ms（60Hz）</b>：这个读数服务的用途是"人眼看的实时位置 + 按键态"，
    /// 不是游戏引擎的输入采样。30Hz 已经看不出卡顿，而采样频率减半意味着
    /// 静止时（也就是绝大多数时候）的无效唤醒也减半 —— 轮询模式的成本全在这里。
    /// </para>
    /// </summary>
    const int PollIntervalMs = 33;

    System.Windows.Forms.Timer? _timer;

    /// <summary>上一次上报过的快照。用来实现"只在真的变了的时候触发 Changed"。</summary>
    PointerState? _last;

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public PointerMonitorMode Mode => PointerMonitorMode.Poll;

    /// <inheritdoc />
    public event EventHandler<PointerStateChangedEventArgs>? Changed;

    /// <summary>
    /// 读<b>此刻</b>的全局指针状态（屏幕坐标 + 当前按键 + 修饰键）。
    ///
    /// <para>
    /// 每次现读，不缓存 —— 指针位置是瞬时事实（见
    /// <see cref="IPointerMonitorProvider.Poll"/> 的"不缓存"约定）。
    /// 三个 API 都不会失败（WinForms 保证返回一个值），所以这里<b>永不返回 null</b>：
    /// 本平台确实读得出来，"读不出来"这个分支在 WinForms 上不存在。
    /// </para>
    ///
    /// <para>
    /// <see cref="PointerState.Source"/> 刻意不填 —— 由 Core 的
    /// <c>PointerMonitorService</c> 按通道统一盖戳，桥接层填了也是白填
    ///（见 <see cref="PointerState.Source"/> 的注释）。
    /// </para>
    /// </summary>
    public PointerState? Poll()
    {
        var pos = Cursor.Position;
        return new PointerState
        {
            X = pos.X,
            Y = pos.Y,
            Buttons = MapMouseButtons(Control.MouseButtons),
            Modifiers = MapModifiers(Control.ModifierKeys),
            DeviceType = PointerDeviceType.Mouse,
        };
    }

    /// <summary>
    /// 查某个按钮此刻是否按着 —— 直接用 <c>Control.MouseButtons</c> 的<b>位域</b>按位判断。
    ///
    /// <para>
    /// <b>刻意不走 <see cref="MapMouseButtons"/></b>：那个函数把多键同时按下
    /// 按优先级塌成一个代表值（见它的注释），拿塌过的结果去答"右键按着没"
    /// 会在左右键同时按下时给出错误的 <c>false</c>。
    /// <c>MouseButtons</c> 本身就是完整位域，逐个成员按位与才是准确的答法 ——
    /// 这正是 <see cref="IPointerMonitorProvider.IsPointerDown"/> 存在的理由。
    /// </para>
    ///
    /// <para>
    /// 与 <see cref="Poll"/> 一样是纯读数、不缓存、不失败，所以<b>永不返回"查不到"</b>：
    /// 本平台确实答得出来。
    /// </para>
    /// </summary>
    public bool IsPointerDown(MouseButton button)
    {
        var native = Control.MouseButtons;
        return button switch
        {
            MouseButton.Left => (native & MouseButtons.Left) != 0,
            MouseButton.Right => (native & MouseButtons.Right) != 0,
            MouseButton.Middle => (native & MouseButtons.Middle) != 0,
            MouseButton.X1 => (native & MouseButtons.XButton1) != 0,
            MouseButton.X2 => (native & MouseButtons.XButton2) != 0,
            // None 不是"一个按钮"，问它恒 false（契约要求不抛）。
            _ => false,
        };
    }

    /// <inheritdoc />
    public void StartWatching()
    {
        if (_timer is not null) return;

        _last = null;
        _timer = new System.Windows.Forms.Timer { Interval = PollIntervalMs };
        _timer.Tick += OnTick;
        _timer.Start();
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        var timer = _timer;
        if (timer is null) return;

        _timer = null;
        timer.Stop();
        timer.Tick -= OnTick;
        timer.Dispose();

        // 清掉比较基准：下次 StartWatching 时第一份快照必须被当成"变了"报出去，
        // 否则订阅方会以为"开始监控了但什么也没发生"。
        _last = null;
    }

    void OnTick(object? sender, EventArgs e)
    {
        var state = Poll();
        if (state is null) return;

        // PointerState 是 record ⇒ == 是值相等，逐字段比位置 / 按键 / 修饰键。
        // 指针静止时这里恒为 true，于是不发事件 —— 这是轮询模式最要紧的一条优化：
        // 30Hz 的采样里绝大多数帧什么都没变，把它们都发出去就是一条稳定的噪音流。
        if (state == _last) return;

        _last = state;
        Changed?.Invoke(this, new PointerStateChangedEventArgs(state));
    }

    /// <summary>
    /// 把 WinForms <c>Control.MouseButtons</c> 的位域映射到 <see cref="MouseButton"/>。
    /// MouseButtons 枚举的位值不是 bit0/bit1（左=0x100000、右=0x200000、中=0x400000、
    /// X1=0x800000、X2=0x1000000），所以不能像 macOS 那样按位移判断，要用枚举成员按位与。
    /// 多键同时按下时按优先级返回一个代表值（Left > Right > Middle > X1 > X2）——
    /// 与 <see cref="PointerEventArgs.Button"/>（单值）的语义对齐。
    /// </summary>
    static MouseButton MapMouseButtons(MouseButtons buttons)
    {
        if ((buttons & MouseButtons.Left) != 0) return MouseButton.Left;
        if ((buttons & MouseButtons.Right) != 0) return MouseButton.Right;
        if ((buttons & MouseButtons.Middle) != 0) return MouseButton.Middle;
        if ((buttons & MouseButtons.XButton1) != 0) return MouseButton.X1;
        if ((buttons & MouseButtons.XButton2) != 0) return MouseButton.X2;
        return MouseButton.None;
    }

    /// <summary>
    /// 把 WinForms <c>Control.ModifierKeys</c>（<c>Keys</c> 位域）映射到 <see cref="ModifierKeys"/>。
    /// Windows 没有 Cmd 键，所以只映射 Ctrl/Shift/Alt。
    /// </summary>
    static ModifierKeys MapModifiers(System.Windows.Forms.Keys keys)
    {
        var mods = ModifierKeys.None;
        if ((keys & System.Windows.Forms.Keys.Control) != 0) mods |= ModifierKeys.Ctrl;
        if ((keys & System.Windows.Forms.Keys.Shift) != 0) mods |= ModifierKeys.Shift;
        if ((keys & System.Windows.Forms.Keys.Alt) != 0) mods |= ModifierKeys.Alt;
        return mods;
    }
}
