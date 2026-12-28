using System.Runtime.InteropServices;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// WinUI 3 桥的全局指针监控：把 Windows 的"指针此刻在屏幕哪儿、按着什么键"接给 Core 的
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
/// <b>为什么走 Win32 而不是托管 API</b>：WinUI 3 没有"读当前鼠标位置"的托管入口 ——
/// <c>PointerPoint.GetCurrentPoint</c> 要求传一个 <c>UIElement</c>，读出来的也是
/// <b>相对那个元素</b>的坐标，与"屏幕坐标"是两回事（那是事件通道干的事，不是这里）。
/// 全局读数只有 <c>user32</c> 给得出：<c>GetCursorPos</c> + <c>GetAsyncKeyState</c>。
/// </para>
///
/// <para>
/// <b>为什么选 <see cref="PointerMonitorMode.Poll"/> 而不是真全局事件源</b>：
/// 与 <c>Mxui.WinForms</c> 那份逐条同因 —— Windows 上只有 <c>WH_MOUSE_LL</c> 低级钩子
/// 能给全局鼠标事件流，而<b>杀软会把 <c>SetWindowsHookEx</c> 当成可疑行为</b>。
/// 一个 UI 框架被 Defender 拦下的代价，远大于"采样间隔内的一次跳变"。
/// </para>
///
/// <para>
/// <b>用 <c>System.Timers.Timer</c></b>（而不是 WinForms 那份的
/// <c>System.Windows.Forms.Timer</c>）：WinUI 没有那个消息泵绑定版的计时器，
/// 于是 Tick 落在线程池线程上，<see cref="Changed"/> 也随之来自任意线程 ——
/// 这正是 <see cref="IPointerMonitorProvider.Changed"/> 契约里"可能来自任意线程"
/// 那句话的由来。两个 <c>GetAsyncKeyState</c> / <c>GetCursorPos</c> 都是纯 Win32 查询，
/// 不碰窗口与 UI 线程亲和性，跨线程调用安全。
/// </para>
/// </summary>
public sealed class PointerMonitorProvider : IPointerMonitorProvider
{
    /// <summary>采样间隔（毫秒）。33ms ≈ 30Hz —— 与 WinForms 那份同一档，理由见其注释。</summary>
    const int PollIntervalMs = 33;

    System.Timers.Timer? _timer;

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
    /// <c>GetCursorPos</c> 失败（极少见：会话未连到输入桌面等）时返回 <c>null</c> ——
    /// 本接口的契约是"拿不到就说拿不到"，绝不用 (0,0) 冒充。
    /// </para>
    ///
    /// <para>
    /// <see cref="PointerState.Source"/> 刻意不填 —— 由 Core 的
    /// <c>PointerMonitorService</c> 按通道统一盖戳。
    /// </para>
    /// </summary>
    public PointerState? Poll()
    {
        if (!GetCursorPos(out var pt)) return null;
        return new PointerState
        {
            X = pt.X,
            Y = pt.Y,
            Buttons = MapPolledButtons(),
            Modifiers = MapPolledModifiers(),
            DeviceType = PointerDeviceType.Mouse,
        };
    }

    /// <summary>
    /// 查某个按钮此刻是否按着 —— 直接对对应虚拟键调 <c>GetAsyncKeyState</c> 判高位。
    ///
    /// <para>
    /// <b>刻意不走 <see cref="MapPolledButtons"/></b>：那个函数把多键同时按下
    /// 按优先级塌成一个代表值（见它的注释），拿塌过的结果去答"右键按着没"
    /// 会在左右键同时按下时给出错误的 <c>false</c>。
    /// 逐个虚拟键单独问才是准确的答法 —— 这正是
    /// <see cref="IPointerMonitorProvider.IsPointerDown"/> 存在的理由。
    /// </para>
    ///
    /// <para>
    /// <b>用 <c>GetAsyncKeyState</c> 而不是 <c>GetKeyboardState</c></b>：
    /// 前者"不管消息队列"、与窗口焦点无关，正合"全局按钮态"的语义；
    /// 后者是线程消息队列级的（GTK3/Win32 那份踩过的坑）。
    /// 本桥的 <see cref="Poll"/> 用的也是前者，两条路读数一致。
    /// </para>
    /// </summary>
    public bool IsPointerDown(MouseButton button)
    {
        var vk = button switch
        {
            MouseButton.Left => VK_LBUTTON,
            MouseButton.Right => VK_RBUTTON,
            MouseButton.Middle => VK_MBUTTON,
            MouseButton.X1 => VK_XBUTTON1,
            MouseButton.X2 => VK_XBUTTON2,
            // None 不是"一个按钮"，问它恒 false（契约要求不抛）。
            _ => 0,
        };

        return vk != 0 && IsKeyDown(vk);
    }

    /// <inheritdoc />
    public void StartWatching()
    {
        if (_timer is not null) return;

        _last = null;
        _timer = new System.Timers.Timer(PollIntervalMs) { AutoReset = true };
        _timer.Elapsed += OnElapsed;
        _timer.Start();
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        var timer = _timer;
        if (timer is null) return;

        _timer = null;
        timer.Stop();
        timer.Elapsed -= OnElapsed;
        timer.Dispose();

        // 清掉比较基准：下次 StartWatching 时第一份快照必须被当成"变了"报出去。
        _last = null;
    }

    void OnElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        var state = Poll();
        if (state is null) return;

        // PointerState 是 record ⇒ == 是值相等。指针静止时恒为 true，不发事件 ——
        // 见 WinForms 那份的同一段注释（30Hz 的采样里绝大多数帧什么都没变）。
        if (state == _last) return;

        _last = state;
        Changed?.Invoke(this, new PointerStateChangedEventArgs(state));
    }

    // —— Win32 互操作 ——
    // WinUI 没有托管的"读当前鼠标位置/按钮"API，走 GetCursorPos + GetAsyncKeyState。

    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vKey);

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    // Win32 virtual-key codes for mouse buttons and modifiers.
    const int VK_LBUTTON = 0x01;
    const int VK_RBUTTON = 0x02;
    const int VK_MBUTTON = 0x04;
    const int VK_XBUTTON1 = 0x05;
    const int VK_XBUTTON2 = 0x06;
    const int VK_SHIFT = 0x10;
    const int VK_CONTROL = 0x11;
    const int VK_MENU = 0x12;     // Alt
    const int VK_LWIN = 0x5B;
    const int VK_RWIN = 0x5C;

    /// <summary>
    /// 用 <c>GetAsyncKeyState</c> 探测鼠标按钮。high bit（0x8000）置位 = 当前按下。
    /// 多键同时按下时按优先级返回一个代表值（Left > Right > Middle > X1 > X2）。
    /// </summary>
    static MouseButton MapPolledButtons()
    {
        if (IsKeyDown(VK_LBUTTON)) return MouseButton.Left;
        if (IsKeyDown(VK_RBUTTON)) return MouseButton.Right;
        if (IsKeyDown(VK_MBUTTON)) return MouseButton.Middle;
        if (IsKeyDown(VK_XBUTTON1)) return MouseButton.X1;
        if (IsKeyDown(VK_XBUTTON2)) return MouseButton.X2;
        return MouseButton.None;
    }

    /// <summary>
    /// 用 <c>GetAsyncKeyState</c> 探测修饰键。Win 键映射到 Cmd（与 Mxui 的 ModifierKeys 语义对齐）。
    /// </summary>
    static ModifierKeys MapPolledModifiers()
    {
        var mods = ModifierKeys.None;
        if (IsKeyDown(VK_CONTROL)) mods |= ModifierKeys.Ctrl;
        if (IsKeyDown(VK_SHIFT)) mods |= ModifierKeys.Shift;
        if (IsKeyDown(VK_MENU)) mods |= ModifierKeys.Alt;
        if (IsKeyDown(VK_LWIN) || IsKeyDown(VK_RWIN)) mods |= ModifierKeys.Cmd;
        return mods;
    }

    /// <summary>GetAsyncKeyState 的 high-bit 判断：返回值最高位为 1 表示当前按下。</summary>
    static bool IsKeyDown(int vKey) => (GetAsyncKeyState(vKey) & 0x8000) != 0;
}
