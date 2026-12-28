using System.Collections.Generic;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// Win32 虚拟键码 ↔ <see cref="Key"/> 的换算。放在键盘桥的公共文件里 ——
/// A 通道（<see cref="KeyboardProvider"/>）与 B 通道（<c>WindowHandler</c> 的消息过滤器）
/// 共用它，避免两份映射漂移（与 Wasm 桥同一条理由）。
///
/// <para>
/// <b>本桥不需要"映射表"</b>：Core 的 <see cref="Key"/> 取值刻意对齐 Win32 虚拟键码
/// （<c>A = 65</c>、<c>Return = 13</c>、<c>LeftShift = 160</c>…），而 WinForms 的
/// <c>Keys</c> 枚举与消息的 <c>wParam</c> 也正是虚拟键码。所以换算就是
/// <b>"剥掉修饰键标志位后直接转型"</b> —— 这是八个桥里最省事的一个，
/// 也是当初把 <see cref="Key"/> 对齐 VK 而不是另起一套编号的收益所在。
/// </para>
///
/// <para>
/// <b>但必须校验"这个码是不是框架认识的键"</b>：键盘上有框架未建模的键
/// （IME 专用键、厂商自定义键、未来的新键位）。Core 的契约是
/// "译不出报 <see cref="Key.None"/>，<b>不猜</b>"（见 <c>KeyEventArgs.Key</c> 注释），
/// 所以这里用一张"已定义值"的集合做闸门 —— 直接 <c>(Key)vk</c> 会造出一个
/// 编译器不拦、<c>ToString()</c> 打印成数字的野枚举值，那正是"猜"。
/// </para>
/// </summary>
internal static class KeyMap
{
    /// <summary>WinForms <c>Keys</c> 里"纯键码"的那一段（其余位是 Shift/Control/Alt 标志）。</summary>
    internal const int KeyCodeMask = 0xFFFF;

    /// <summary>框架已建模的 <see cref="Key"/> 取值集合（构造一次，之后只读）。</summary>
    static readonly HashSet<int> Known = BuildKnown();

    static HashSet<int> BuildKnown()
    {
        var set = new HashSet<int>();
        foreach (var value in (int[])System.Enum.GetValues(typeof(Key)))
        {
            // 别名成员（PageUp/Prior、CapsLock/Capital…）同值，HashSet 自然去重。
            set.Add(value);
        }
        return set;
    }

    /// <summary>
    /// 虚拟键码 → <see cref="Key"/>。框架没建模的码返回 <see cref="Key.None"/>。
    /// </summary>
    /// <param name="virtualKey">
    /// 裸虚拟键码（不是 WinForms 的 <c>Keys</c>：那里面还混着
    /// <c>Keys.Shift = 0x10000</c> 这类标志位，要用 <see cref="KeyCodeMask"/> 剥掉）。
    /// </param>
    internal static Key ToKey(int virtualKey)
        => Known.Contains(virtualKey) ? (Key)virtualKey : Key.None;

    /// <summary>把 WinForms 的 <c>Keys</c>（含修饰标志）折成裸虚拟键码。</summary>
    internal static int ToVirtualKey(System.Windows.Forms.Keys keys)
        => (int)keys & KeyCodeMask;
}

/// <summary>
/// WinForms 的键盘状态查询（A 通道）—— <b>八个桥里唯一真正的 OS 级实现</b>。
///
/// <para>
/// 走 <c>GetAsyncKeyState</c>：读的是<b>系统输入队列的当前状态</b>，
/// 因此不要求本进程有焦点、也不要求该键的事件曾经到过本进程 ——
/// 一个常驻托盘/挂件形态的应用想判断"用户此刻按着 Ctrl 吗"得到的答案是真的。
/// 这是浏览器（Wasm）、GTK、WinUI 都做不到的（那几家的诚实边界见各自 provider 的注释）。
/// </para>
///
/// <para>
/// <b>无状态</b>：每次调用直接问系统，不缓存、不订阅任何事件 —— 与
/// <see cref="IKeyboardProvider"/> 的"每次调用都问平台，不缓存"契约一致，
/// 也就不需要像 Wasm/GTK 那样维护一份"跟踪态"。
/// </para>
///
/// <para>
/// <b>已知边界</b>：① 跨会话读不到（锁屏、UAC 提权提示期间，那些键不属于本会话）；
/// ② 它只能回答"按着没有"，<b>不能</b>回答"按了多久/按过几次"（那是事件侧的事）；
/// ③ 触摸键盘、IME 组合过程中的软键不会被它看见（它们不产生虚拟键的物理按下）。
/// </para>
/// </summary>
public sealed class KeyboardProvider : IKeyboardProvider, IHardwareKeyboardSource
{
    public HardwareKeyboardPresence HardwareKeyboard => Platform.WindowsHardwareKeyboard.Read();
    public event EventHandler? HardwareKeyboardChanged { add { } remove { } }
    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public bool IsKeyDown(Key key)
    {
        // Key.None 是"没有键"这个占位值，不是 VK 0；出界值（框架枚举里没有对应 VK 的）
        // 一律如实回 false —— 与契约"读不到就 false、不抛"一致。
        var vk = (int)key;
        if (vk <= 0 || vk > 0xFE) return false;

        // 只取最高位：最低位是"自上次调用以来被按过"的一次性标志，读它会让
        // 两次查询互相影响（第一次读到 true、第二次变 false），与"此刻按着没有"无关。
        return (User32Interop.GetAsyncKeyState(vk) & 0x8000) != 0;
    }
}
