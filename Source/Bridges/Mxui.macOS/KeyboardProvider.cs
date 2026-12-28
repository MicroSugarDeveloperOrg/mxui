using System.Collections.Generic;
using AppKit;
using CoreGraphics;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// macOS 的虚拟键码（<c>CGKeyCode</c> / Carbon 的 <c>kVK_*</c>）↔ <see cref="Key"/> 换算。
/// A 通道（<see cref="KeyboardProvider"/>）与 B 通道（<c>WindowHandler</c> 的本地事件监视器）
/// 共用它，避免两份映射漂移（与 WinForms / WinUI / Wasm 桥同一条理由）。
///
/// <para>
/// <b>本桥必须查表，而且必须双向</b>：macOS 的键码是 <b>ANSI 物理位置</b>
/// （<c>0 = A</c>、<c>1 = S</c>、<c>6 = Z</c>…），与 Win32 虚拟键码毫无对应关系；
/// 而 A 通道拿到的入参是 Core 的 <see cref="Key"/>（= VK），
/// B 通道拿到的入参是键码 —— 所以同一张表要能<b>正反两查</b>。
/// 表只写一份、两个方向的索引都从它建出来，改键位时不可能只改到一半。
/// </para>
///
/// <para>
/// 键码是"物理位置"而非字符：Shift+1 报的仍是 <c>kVK_ANSI_1</c>，
/// 大小写与符号由修饰键决定 —— 与 Core "按键身份与修饰键分开表达"的立场天然吻合。
/// 译不出的键码返回 <see cref="Key.None"/>，不猜。
/// </para>
/// </summary>
internal static class MacKeyMap
{
    /// <summary>
    /// 键码 ↔ <see cref="Key"/> 的权威表。取值来自 <c>HIToolbox/Events.h</c> 的 <c>kVK_*</c> 常量。
    /// <b>只改这一处</b> —— 两个方向的字典都由它派生。
    /// </summary>
    static readonly (ushort Code, Key Key)[] Table =
    {
        // 字母（ANSI 位置，注意顺序是键盘物理排布而不是字母序）
        (0x00, Key.A), (0x0B, Key.B), (0x08, Key.C), (0x02, Key.D), (0x0E, Key.E),
        (0x03, Key.F), (0x05, Key.G), (0x04, Key.H), (0x22, Key.I), (0x26, Key.J),
        (0x28, Key.K), (0x25, Key.L), (0x2E, Key.M), (0x2D, Key.N), (0x1F, Key.O),
        (0x23, Key.P), (0x0C, Key.Q), (0x0F, Key.R), (0x01, Key.S), (0x11, Key.T),
        (0x20, Key.U), (0x09, Key.V), (0x0D, Key.W), (0x07, Key.X), (0x10, Key.Y),
        (0x06, Key.Z),

        // 主键盘数字行
        (0x1D, Key.D0), (0x12, Key.D1), (0x13, Key.D2), (0x14, Key.D3), (0x15, Key.D4),
        (0x17, Key.D5), (0x16, Key.D6), (0x1A, Key.D7), (0x1C, Key.D8), (0x19, Key.D9),

        // 符号键（按 ANSI 位置归到对应的 OEM 键上）
        (0x18, Key.OemPlus),          // '='
        (0x1B, Key.OemMinus),         // '-'
        (0x21, Key.OemOpenBrackets),  // '['
        (0x1E, Key.OemCloseBrackets), // ']'
        (0x2A, Key.OemBackslash),     // '\'
        (0x29, Key.OemSemicolon),     // ';'
        (0x27, Key.OemQuotes),        // '\''
        (0x2B, Key.OemComma),         // ','
        (0x2F, Key.OemPeriod),        // '.'
        (0x2C, Key.OemQuestion),      // '/'
        (0x32, Key.OemTilde),         // '`'

        // 编辑与导航
        (0x33, Key.Back),             // Delete（退格）
        (0x30, Key.Tab),
        (0x24, Key.Return),
        (0x35, Key.Escape),
        (0x31, Key.Space),
        (0x73, Key.Home),
        (0x77, Key.End),
        (0x74, Key.Prior),            // PageUp
        (0x79, Key.Next),             // PageDown
        (0x7B, Key.Left),
        (0x7C, Key.Right),
        (0x7D, Key.Down),
        (0x7E, Key.Up),
        (0x75, Key.Delete),           // Forward Delete
        (0x72, Key.Help),             // Help / Insert（同一物理键位）

        // 小键盘
        (0x41, Key.Decimal),          // Keypad .
        (0x43, Key.Multiply),
        (0x45, Key.Add),
        (0x47, Key.Clear),            // Keypad Clear
        (0x4B, Key.Divide),
        (0x4C, Key.Return),           // Keypad Enter —— 与主 Enter 同键位语义
        (0x4E, Key.Subtract),
        (0x51, Key.OemPlus),          // Keypad =（VK 侧无独立键位，归到 OemPlus）
        (0x52, Key.NumPad0), (0x53, Key.NumPad1), (0x54, Key.NumPad2), (0x55, Key.NumPad3),
        (0x56, Key.NumPad4), (0x57, Key.NumPad5), (0x58, Key.NumPad6), (0x59, Key.NumPad7),
        (0x5B, Key.NumPad8), (0x5C, Key.NumPad9),

        // 功能键（映射到 VK_F1..F20）
        (0x7A, Key.F1), (0x78, Key.F2), (0x63, Key.F3), (0x76, Key.F4), (0x60, Key.F5),
        (0x61, Key.F6), (0x62, Key.F7), (0x64, Key.F8), (0x65, Key.F9), (0x6D, Key.F10),
        (0x67, Key.F11), (0x6F, Key.F12), (0x69, Key.F13), (0x6B, Key.F14), (0x71, Key.F15),
        (0x6A, Key.F16), (0x40, Key.F17), (0x4F, Key.F18), (0x50, Key.F19), (0x5A, Key.F20),

        // 修饰键的物理左右
        (0x38, Key.LeftShift), (0x3C, Key.RightShift),
        (0x3B, Key.LeftCtrl), (0x3E, Key.RightCtrl),
        (0x3A, Key.LeftAlt), (0x3D, Key.RightAlt),   // Option
        (0x37, Key.LWin), (0x36, Key.RWin),          // Command → VK 的 LWin/RWin 位
        (0x39, Key.Capital),                         // CapsLock

        // 键盘上的系统/媒体键（macOS 的 F 区默认就是这些）
        (0x48, Key.VolumeUp), (0x49, Key.VolumeDown), (0x4A, Key.VolumeMute),
    };

    static readonly Dictionary<ushort, Key> ByCode = BuildByCode();

    static readonly Dictionary<Key, ushort> ByKey = BuildByKey();

    static Dictionary<ushort, Key> BuildByCode()
    {
        var map = new Dictionary<ushort, Key>(Table.Length);
        foreach (var (code, key) in Table)
        {
            // 键码表里可能出现同一 Key 落在两个码上（如 Keypad Enter 与 Return）——
            // 反向索引取先出现的那条，正向不受影响。
            if (!map.ContainsKey(code)) map.Add(code, key);
        }
        return map;
    }

    static Dictionary<Key, ushort> BuildByKey()
    {
        var map = new Dictionary<Key, ushort>(Table.Length);
        foreach (var (code, key) in Table)
        {
            if (!map.ContainsKey(key)) map.Add(key, code);
        }
        return map;
    }

    /// <summary>键码 → <see cref="Key"/>。表里没有的码返回 <see cref="Key.None"/>。</summary>
    internal static Key ToKey(ushort keyCode)
        => ByCode.TryGetValue(keyCode, out var key) ? key : Key.None;

    /// <summary>
    /// <see cref="Key"/> → 键码（A 通道查状态要反过来查）。表里没有的键返回 <c>0</c> =
    /// "问不出这个键" —— 调用方据此如实回 <c>false</c>，而不是拿一个错码去问平台。
    /// </summary>
    internal static ushort ToKeyCode(Key key)
        => ByKey.TryGetValue(key, out var code) ? code : (ushort)0;

    /// <summary>
    /// <c>NSEvent.ModifierFlags</c> → <see cref="ModifierKeys"/>。
    /// Command 才是 macOS 的 "Cmd"，Option 归 Alt。
    /// </summary>
    internal static ModifierKeys ToModifiers(NSEventModifierMask flags)
    {
        var result = ModifierKeys.None;
        if ((flags & NSEventModifierMask.ShiftKeyMask) != 0) result |= ModifierKeys.Shift;
        if ((flags & NSEventModifierMask.ControlKeyMask) != 0) result |= ModifierKeys.Ctrl;
        if ((flags & NSEventModifierMask.AlternateKeyMask) != 0) result |= ModifierKeys.Alt;
        if ((flags & NSEventModifierMask.CommandKeyMask) != 0) result |= ModifierKeys.Cmd;
        // FunctionKeyMask（Fn）与 AlphaShiftKeyMask（CapsLock）刻意不映射：
        // 前者是键盘硬件层的修饰，后者是"锁定态"而不是"按着"—— 与其它桥"不猜"同一条立场。
        return result;
    }
}

/// <summary>
/// macOS 的键盘状态查询（A 通道）。
///
/// <para>
/// 走 <c>CGEventSourceGetKeyState</c>（<c>CGEventSource.GetKeyState</c>）读
/// <see cref="CGEventSourceStateID.CombinedSession"/> —— 这是<b>系统级</b>的键状态：
/// 不要求本进程有焦点、也不要求该键的事件曾经到过本进程，
/// 与 WinForms 桥的 <c>GetAsyncKeyState</c> 是同一种"真·OS 查询"
/// （八个桥里只有这两个做得到）。
/// </para>
///
/// <para>
/// <b>无状态</b>：每次调用直接问系统，不缓存、不订阅任何事件，
/// 因此不需要像 Wasm / GTK 桥那样维护"事件跟踪态"，也不会有"幽灵按键"。
/// </para>
///
/// <para>
/// <b>已知边界</b>：① 需要"辅助功能"权限之外的场景无限制，但读到的状态只覆盖本用户会话
/// （锁屏 / 快速用户切换期间读不到）；② 它只回答"此刻按着没有"，
/// 不回答"按了多久 / 按过几次"（那是事件侧的事）；
/// ③ 触摸栏与输入法组合过程中的软键不会产生物理键状态。
/// </para>
/// </summary>
public sealed partial class KeyboardProvider : IKeyboardProvider
{
    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public bool IsKeyDown(Key key)
    {
        var keyCode = MacKeyMap.ToKeyCode(key);
        // 0 = 表里没有这个键（框架枚举里那些 macOS 键盘上根本不存在的键位）。
        // 如实回 false，而不是拿 0（= 'A' 的键码）去问平台 —— 那会得到"按着 A 就报 VolumeUp 按着"。
        if (keyCode == 0) return false;

        return CGEventSource.GetKeyState(CGEventSourceStateID.CombinedSession, keyCode);
    }
}
