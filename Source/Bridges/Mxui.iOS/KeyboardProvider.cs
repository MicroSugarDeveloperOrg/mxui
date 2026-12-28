using System.Collections.Generic;
using MicroSugar.Mxui.Input;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// iOS 的 HID 用法码（<c>UIKeyboardHidUsage</c>）↔ <see cref="Key"/> 换算。
/// A 通道（<see cref="KeyboardProvider"/>）与 B 通道（<c>SafeAreaContentHost</c> 的
/// <c>Presses*</c> 回调）共用它，避免两份映射漂移（与其余七桥同一条理由）。
///
/// <para>
/// <b>本桥要查表，而且是"有规律的表"</b>：iOS 报的是 <b>USB HID Usage</b>
/// （<c>KeyboardA = 0x04</c>、<c>Keyboard1 = 0x1E</c>、<c>KeyboardF1 = 0x3A</c>…），
/// 与 Win32 虚拟键码没有数值对应关系。好在字母与数字连号，可以算；
/// 其余逐条列出。
/// </para>
///
/// <para>
/// 大小写与符号不参与映射：HID 报的是物理键位，Shift/CapsLock 走
/// <see cref="ToModifiers"/> —— 与 Core "按键身份与修饰键分开表达"的立场一致。
/// 译不出的码返回 <see cref="Key.None"/>，不猜。
/// </para>
///
/// <para>
/// ⚠️ <b>这套通道只在"接了硬件键盘"时才有事件</b>：软键盘（系统输入法）不产生
/// <c>UIPress</c> —— 它走的是文本输入通道，与 Core 的按键通道是两件事
/// （见 <c>KeyEventArgs</c> 的"文本录入不在本通道"）。所以本桥的按键能力
/// 只对配了蓝牙/智能接点键盘的 iPad/iPhone 有意义。
/// </para>
/// </summary>
internal static class IosKeyMap
{
    // CA1416：UIKit 把整个 UIKeyboardHidUsage 枚举标注为 iOS 13.4+。
    //
    // ⚠ 前提已变（2026-10-01）：本桥的 SupportedOSPlatformVersion 从 13.0 提到 **15.0**
    // （iOS 27 SDK 的硬下限，低于它无法构建，见 Mxui.iOS.csproj）。13.4 的标注现已整体落在
    // 下限之下，**不再产生任何警告**；下面这个 pragma 保留 —— 对已消除的警告零成本，
    // 且能兜住将来 SDK 把个别成员标注到 15.0 以上的情况。
    //
    // 这里局部关掉是**有据可查**的，不是图省事：
    //   ① 枚举成员只是一组编译期常量，13.0 的机器上"读一个常量"不会执行任何 UIKit 代码；
    //   ② 真正的 API 触点（UIPress.Key）在调用侧有运行时版本守卫，见
    //      SafeAreaContentHost 的 RoutePresses —— 13.4 以下压根走不到这里；
    //   ③ 本表是纯函数（码 → 枚举），没有平台副作用，无法"在旧系统上失败"。
    // 与 Android 桥局部 #pragma disable CA1422（GetRealMetrics 无替代品）是同一种处置。
#pragma warning disable CA1416
    /// <summary>HID 用法码 → <see cref="Key"/>。译不出返回 <see cref="Key.None"/>。</summary>
    internal static Key ToKey(UIKeyboardHidUsage usage) => usage switch
    {
        // 字母：HID 的 0x04..0x1D 恰好是 A..Z（物理排布无跳号），映射到 VK_A(65)..VK_Z(90)。
        >= UIKeyboardHidUsage.KeyboardA and <= UIKeyboardHidUsage.KeyboardZ
            => (Key)((int)usage - (int)UIKeyboardHidUsage.KeyboardA + (int)Key.A),

        // 数字：HID 的 0x1E..0x26 是 1..9，0x27 是 0（0 排在 9 后面）。
        >= UIKeyboardHidUsage.Keyboard1 and <= UIKeyboardHidUsage.Keyboard9
            => (Key)((int)usage - (int)UIKeyboardHidUsage.Keyboard1 + (int)Key.D1),
        UIKeyboardHidUsage.Keyboard0 => Key.D0,

        // 编辑与导航
        UIKeyboardHidUsage.KeyboardReturnOrEnter => Key.Return,
        UIKeyboardHidUsage.KeyboardEscape => Key.Escape,
        UIKeyboardHidUsage.KeyboardDeleteOrBackspace => Key.Back,
        UIKeyboardHidUsage.KeyboardTab => Key.Tab,
        UIKeyboardHidUsage.KeyboardSpacebar => Key.Space,
        UIKeyboardHidUsage.KeyboardInsert => Key.Insert,
        UIKeyboardHidUsage.KeyboardHome => Key.Home,
        UIKeyboardHidUsage.KeyboardEnd => Key.End,
        UIKeyboardHidUsage.KeyboardPageUp => Key.Prior,
        UIKeyboardHidUsage.KeyboardPageDown => Key.Next,
        UIKeyboardHidUsage.KeyboardDeleteForward => Key.Delete,
        UIKeyboardHidUsage.KeyboardRightArrow => Key.Right,
        UIKeyboardHidUsage.KeyboardLeftArrow => Key.Left,
        UIKeyboardHidUsage.KeyboardDownArrow => Key.Down,
        UIKeyboardHidUsage.KeyboardUpArrow => Key.Up,
        UIKeyboardHidUsage.KeyboardHelp => Key.Help,

        // 符号键（按 ANSI 位置归到对应的 OEM 键上）
        UIKeyboardHidUsage.KeyboardHyphen => Key.OemMinus,
        UIKeyboardHidUsage.KeyboardEqualSign => Key.OemPlus,
        UIKeyboardHidUsage.KeyboardOpenBracket => Key.OemOpenBrackets,
        UIKeyboardHidUsage.KeyboardCloseBracket => Key.OemCloseBrackets,
        UIKeyboardHidUsage.KeyboardBackslash => Key.OemBackslash,
        UIKeyboardHidUsage.KeyboardNonUSBackslash => Key.OemPipe,
        UIKeyboardHidUsage.KeyboardSemicolon => Key.OemSemicolon,
        UIKeyboardHidUsage.KeyboardQuote => Key.OemQuotes,
        UIKeyboardHidUsage.KeyboardGraveAccentAndTilde => Key.OemTilde,
        UIKeyboardHidUsage.KeyboardComma => Key.OemComma,
        UIKeyboardHidUsage.KeyboardPeriod => Key.OemPeriod,
        UIKeyboardHidUsage.KeyboardSlash => Key.OemQuestion,

        // 状态键
        UIKeyboardHidUsage.KeyboardCapsLock => Key.Capital,
        UIKeyboardHidUsage.KeypadNumLock => Key.NumLock,
        UIKeyboardHidUsage.KeyboardScrollLock => Key.Scroll,
        UIKeyboardHidUsage.KeyboardPause => Key.Pause,
        UIKeyboardHidUsage.KeyboardPrintScreen => Key.Snapshot,

        // 功能键：HID 的 0x3A..0x45 是 F1..F12（连号，可以算），F13+ 单独列。
        >= UIKeyboardHidUsage.KeyboardF1 and <= UIKeyboardHidUsage.KeyboardF12
            => (Key)((int)usage - (int)UIKeyboardHidUsage.KeyboardF1 + (int)Key.F1),
        UIKeyboardHidUsage.KeyboardF13 => Key.F13,
        UIKeyboardHidUsage.KeyboardF14 => Key.F14,
        UIKeyboardHidUsage.KeyboardF15 => Key.F15,
        UIKeyboardHidUsage.KeyboardF16 => Key.F16,
        UIKeyboardHidUsage.KeyboardF17 => Key.F17,
        UIKeyboardHidUsage.KeyboardF18 => Key.F18,
        UIKeyboardHidUsage.KeyboardF19 => Key.F19,
        UIKeyboardHidUsage.KeyboardF20 => Key.F20,
        UIKeyboardHidUsage.KeyboardF21 => Key.F21,
        UIKeyboardHidUsage.KeyboardF22 => Key.F22,
        UIKeyboardHidUsage.KeyboardF23 => Key.F23,
        UIKeyboardHidUsage.KeyboardF24 => Key.F24,

        // 小键盘
        UIKeyboardHidUsage.KeypadSlash => Key.Divide,
        UIKeyboardHidUsage.KeypadAsterisk => Key.Multiply,
        UIKeyboardHidUsage.KeypadHyphen => Key.Subtract,
        UIKeyboardHidUsage.KeypadPlus => Key.Add,
        UIKeyboardHidUsage.KeypadEnter => Key.Return,
        UIKeyboardHidUsage.KeypadPeriod => Key.Decimal,
        UIKeyboardHidUsage.KeypadEqualSign => Key.OemPlus,
        UIKeyboardHidUsage.Keypad1 => Key.NumPad1,
        UIKeyboardHidUsage.Keypad2 => Key.NumPad2,
        UIKeyboardHidUsage.Keypad3 => Key.NumPad3,
        UIKeyboardHidUsage.Keypad4 => Key.NumPad4,
        UIKeyboardHidUsage.Keypad5 => Key.NumPad5,
        UIKeyboardHidUsage.Keypad6 => Key.NumPad6,
        UIKeyboardHidUsage.Keypad7 => Key.NumPad7,
        UIKeyboardHidUsage.Keypad8 => Key.NumPad8,
        UIKeyboardHidUsage.Keypad9 => Key.NumPad9,
        UIKeyboardHidUsage.Keypad0 => Key.NumPad0,

        // 修饰键的物理左右（HID 的 0xE0..0xE7 正好与 Core 的左右修饰键一一对应）
        UIKeyboardHidUsage.KeyboardLeftControl => Key.LeftCtrl,
        UIKeyboardHidUsage.KeyboardLeftShift => Key.LeftShift,
        UIKeyboardHidUsage.KeyboardLeftAlt => Key.LeftAlt,
        UIKeyboardHidUsage.KeyboardLeftGui => Key.LWin,
        UIKeyboardHidUsage.KeyboardRightControl => Key.RightCtrl,
        UIKeyboardHidUsage.KeyboardRightShift => Key.RightShift,
        UIKeyboardHidUsage.KeyboardRightAlt => Key.RightAlt,
        UIKeyboardHidUsage.KeyboardRightGui => Key.RWin,

        _ => Key.None,   // 译不出不猜（国际键、厂商自定义键、多媒体键…）
    };
#pragma warning restore CA1416

    /// <summary>
    /// <c>UIKeyModifierFlags</c> → <see cref="ModifierKeys"/>。
    /// <c>Command</c> 才是 macOS/iOS 的 Cmd；<c>Alternate</c> 是 Option，归 Alt。
    /// </summary>
    internal static ModifierKeys ToModifiers(UIKeyModifierFlags flags)
    {
        var result = ModifierKeys.None;
        if ((flags & UIKeyModifierFlags.Shift) != 0) result |= ModifierKeys.Shift;
        if ((flags & UIKeyModifierFlags.Control) != 0) result |= ModifierKeys.Ctrl;
        if ((flags & UIKeyModifierFlags.Alternate) != 0) result |= ModifierKeys.Alt;
        if ((flags & UIKeyModifierFlags.Command) != 0) result |= ModifierKeys.Cmd;
        // AlphaShift（CapsLock）与 NumericPad 刻意不映射：前者是"锁定态"而不是"按着"，
        // 后者是"事件来自小键盘"的来源标记 —— 与其余七桥"分不出就报 None"同一条立场。
        return result;
    }
}

/// <summary>
/// iOS 侧的按键状态跟踪（进程一份）。与 GTK3 / GTK4 / Wasm 桥那份同构：
/// iOS 没有"读系统键盘瞬时状态"的 API（UIKit 既不给 <c>GetKeyState</c> 式的入口，
/// 也没有 GTK 的 <c>keymap state</c>），所以只能由内容宿主在收到 <c>UIPress</c> 时
/// 往这里记一笔。<c>static</c> 的理由是"同一时刻只有一把键盘"，多窗口共享同一份状态。
/// </summary>
internal static class KeyboardState
{
    static readonly object Gate = new();
    static readonly HashSet<Key> Pressed = new();

    internal static void Press(Key key)
    {
        if (key == Key.None) return;
        lock (Gate) Pressed.Add(key);
    }

    internal static void Release(Key key)
    {
        if (key == Key.None) return;
        lock (Gate) Pressed.Remove(key);
    }

    /// <summary>
    /// 清空。窗口失活 / 内容宿主被摘走时调用 —— 否则"按住某键切走"会留下
    /// 永远按着的幽灵键（iOS 上还会因为 <c>PressesCancelled</c> 有时不送达而更容易残留）。
    /// </summary>
    internal static void Clear()
    {
        lock (Gate) Pressed.Clear();
    }

    internal static bool IsDown(Key key)
    {
        lock (Gate) return Pressed.Contains(key);
    }
}

/// <summary>
/// iOS 的键盘状态查询（A 通道）。<b>诚实边界</b>见下。
///
/// <para>
/// <b>这是"事件跟踪态"，不是 OS 级查询。</b>UIKit 没有能直接问"此刻某键按着没有"的 API
/// （桌面端的 <c>GetAsyncKeyState</c> / <c>CGEventSourceGetKeyState</c> 在 iOS 上没有对应物）。
/// 所以本实现只回答"<b>本应用收到过按下、且还没收到抬起</b>的那些键" ——
/// 有效范围＝<b>接了硬件键盘、且内容宿主是第一响应者</b>期间。
/// </para>
///
/// <para>
/// <b>与 GTK3 / GTK4 / Wasm 桥保持同一种精度</b>：那三家的 A 通道也是同一个形态
/// （GTK3 明明还能查修饰键的实时状态，为了两个 GTK 桥行为一致也刻意没用）。
/// 本仓最该避免的就是同族桥行为分裂，所以这里不为"多一点点精度"另起一套。
/// </para>
///
/// <para>
/// 因此本桥的 <see cref="IsSupported"/> 报 <c>true</c>：查询本身是可用且有明确定义的
/// （失焦 / 无硬件键盘时恒 <c>false</c>，这与"没按键"是同一个答案，不构成误导）。
/// 它<b>不是</b>在说"和 macOS 桥一样能读全局键盘"。
/// </para>
/// </summary>
public sealed partial class KeyboardProvider : IKeyboardProvider
{
    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public bool IsKeyDown(Key key) => KeyboardState.IsDown(key);
}
