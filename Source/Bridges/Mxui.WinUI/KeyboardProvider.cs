using MicroSugar.Mxui.Input;
using Microsoft.UI.Input;
using Windows.System;
using Windows.UI.Core;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// WinUI 的 <c>VirtualKey</c> ↔ <see cref="Key"/> 换算。A 通道（<see cref="KeyboardProvider"/>）
/// 与 B 通道（<c>WindowHandler</c> 的根元素按键路由）共用它，避免两份映射漂移
/// （与 WinForms / Wasm 桥同一条理由）。
///
/// <para>
/// <b>本桥也不需要"映射表"</b>：WinUI 的 <c>Windows.System.VirtualKey</c> 取值就是
/// Win32 虚拟键码（<c>A = 65</c>、<c>Enter = 13</c>、<c>F1 = 112</c>…），
/// 而 Core 的 <see cref="Key"/> 刻意对齐同一套编号 ⇒ 换算是<b>直接转型</b>。
/// </para>
///
/// <para>
/// <b>但必须校验"这个码是不是框架认识的键"</b>：<c>VirtualKey</c> 的空间比物理键盘大得多
/// —— 手柄按键（<c>GamepadA = 195</c>…）、遥控器键（<c>GamepadLeftThumbstickButton</c>…）、
/// 各类 <c>VirtualKey.Mouse*</c> 都在同一个枚举里。直接 <c>(Key)(int)vk</c> 会造出
/// 编译器不拦、<c>ToString()</c> 打印成数字的野枚举值 —— 那正是 Core 契约里说的"猜"
/// （"译不出报 <see cref="Key.None"/>，不猜"）。所以与 WinForms 桥一样用"已定义值"集合做闸门。
/// </para>
/// </summary>
internal static class WinUIKeyMap
{
    /// <summary>框架已建模的 <see cref="Key"/> 取值集合（构造一次，之后只读）。</summary>
    static readonly HashSet<int> Known = BuildKnown();

    static HashSet<int> BuildKnown()
    {
        var set = new HashSet<int>();
        foreach (var value in (int[])Enum.GetValues(typeof(Key)))
        {
            // 别名成员（PageUp/Prior、CapsLock/Capital…）同值，HashSet 自然去重。
            set.Add(value);
        }
        return set;
    }

    /// <summary>
    /// <c>VirtualKey</c> → <see cref="Key"/>。框架没建模的键返回 <see cref="Key.None"/>。
    /// </summary>
    internal static Key ToKey(VirtualKey virtualKey)
    {
        var code = (int)virtualKey;
        return Known.Contains(code) ? (Key)code : Key.None;
    }

    /// <summary>
    /// 此刻的修饰键状态。
    ///
    /// <para>
    /// WinUI 的按键事件参数<b>不带</b>修饰键信息（<c>KeyRoutedEventArgs</c> 只有
    /// <c>Key</c> / <c>KeyStatus</c> / <c>OriginalKey</c>），所以与 WinForms 桥一样
    /// 单独问一次平台 —— 只是这里没有 <c>Control.ModifierKeys</c> 那样的现成入口，
    /// 得逐个查三个修饰键（<c>Shift</c> / <c>Control</c> / <c>Menu</c>）。
    /// </para>
    ///
    /// <para>
    /// <b>Windows 键刻意不映射成 <see cref="ModifierKeys.Cmd"/></b>：与 WinForms / Wasm / GTK 桥
    /// 同一条立场 —— 那是 macOS 的 Command 语义，在 Windows 上把它接上去只会让
    /// "Cmd+X"这类跨平台快捷键在 Windows 上被 Win 键意外触发。
    /// </para>
    /// </summary>
    internal static ModifierKeys CurrentModifiers()
    {
        var result = ModifierKeys.None;
        if (IsDown(VirtualKey.Shift)) result |= ModifierKeys.Shift;
        if (IsDown(VirtualKey.Control)) result |= ModifierKeys.Ctrl;
        if (IsDown(VirtualKey.Menu)) result |= ModifierKeys.Alt;
        return result;
    }

    /// <summary>本线程视角下某虚拟键是否按着（<c>GetKeyState</c> 语义，见 provider 的注释）。</summary>
    internal static bool IsDown(VirtualKey virtualKey)
    {
        // 只取 Down 位：Locked 位（CapsLock / NumLock 的"锁定"）不是"按着"。
        var state = InputKeyboardSource.GetKeyStateForCurrentThread(virtualKey);
        return (state & CoreVirtualKeyStates.Down) != 0;
    }
}

/// <summary>
/// WinUI 的键盘状态查询（A 通道）。
///
/// <para>
/// 走 <c>InputKeyboardSource.GetKeyStateForCurrentThread</c>（WinAppSDK 1.0+ 的正式 API），
/// 语义等同 Win32 的 <c>GetKeyState</c> —— <b>线程级"当前输入消息时刻"的键状态</b>，
/// 也正是 WPF <c>Keyboard.IsKeyDown</c> 所依据的同一层原语。
/// </para>
///
/// <para>
/// <b>与 WinForms 桥的区别（诚实边界）</b>：WinForms 那份走 <c>GetAsyncKeyState</c>，
/// 读的是<b>系统输入队列</b>，所以本进程没焦点时也能答对；本实现读的是<b>本线程的输入队列</b>，
/// 只在"本应用是前台"期间准确，失焦后读到的是旧值/全假。
/// <c>IsSupported = true</c> 指的就是这套语义可用 ——
/// 它<b>不是</b>在说"和 WinForms 一样能读全局"（读全局在 WinUI 里没有对应入口：
/// <c>CoreWindow</c> 在 WinUI 3 里已不存在）。
/// </para>
///
/// <para>
/// <b>无状态</b>：每次调用直接问平台，不缓存、不订阅任何按键事件，
/// 因此不需要像 Wasm / GTK 桥那样维护一份"事件跟踪态"，也不会有"幽灵按键"
/// （按住某键切走再切回来时，跟踪态会残留）。
/// </para>
///
/// <para>
/// ⚠️ <b>必须在 UI 线程调用</b>：该 API 查的是"当前线程"的输入状态，
/// 从后台线程调用只会得到一份与界面无关的空状态（框架不拦、也不抛）。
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
        // Key.None 是"没有键"这个占位值，不是 VK 0；框架枚举里没有对应 VirtualKey 的
        // 取值一律如实回 false —— 与契约"读不到就 false、不抛"一致。
        var code = (int)key;
        if (code <= 0 || code > 0xFE) return false;

        return WinUIKeyMap.IsDown((VirtualKey)code);
    }
}
