using System.Collections.Generic;
using MicroSugar.Mxui.Input;

// ⚠️ 本文件刻意不 `using Gtk;`：Gtk#/GirCore 里存在与框架 `Input.Key` 同名的类型，
// 一起进作用域会让每个 `Key` 变成 CS0104 二义性。这里只需要 `Gdk.ModifierType`，用全名即可。
// 命名空间与桥里其它文件保持一致（GTK4 无此遮蔽风险，但仍照规矩写）。
namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// GDK 键值（<c>keyval</c>）↔ <see cref="Key"/> 的换算。
///
/// <para>
/// <b>与 <c>Mxui.GTK</c> 里那份是同一张表、刻意的重复</b>：GDK 的 keyval 空间在 GTK3 / GTK4
/// 是同一套（可打印字符 = Unicode 码点，功能键落在 <c>0xFFxx</c>），但两个桥分属
/// <c>netstandard2.0</c> 与 <c>net10.0</c>、各自独立成程序集，没有共享源码的位置。
/// 两个 GTK 桥的键位映射必须<b>逐条一致</b> —— 改这张表时另一份要一起改
/// （判据：同一个物理键在 GTK3 与 GTK4 样例里必须报出同一个 <see cref="Key"/>）。
/// </para>
///
/// <para>
/// 大小写不参与映射：GDK 报的 keyval 是"未加 Shift 的那个字符"，Shift 走
/// <see cref="ToModifiers"/> —— 与 Core "按键身份与修饰键分开表达"的立场一致。
/// 译不出的 keyval 返回 <see cref="Key.None"/>，不猜。
/// </para>
/// </summary>
internal static class Gtk4KeyMap
{
    /// <summary>keyval → <see cref="Key"/>。译不出返回 <see cref="Key.None"/>。</summary>
    internal static Key ToKey(uint keyval) => keyval switch
    {
        // 字母：keyval 是小写码点（'a' = 97），Core 要的是 VK 那一套（Key.A = 65）。
        >= 0x061 and <= 0x07A => (Key)(keyval - 0x20),

        // 数字：ASCII '0'..'9' 与 VK_0..VK_9 同值，可直接过。
        >= 0x030 and <= 0x039 => (Key)keyval,

        0x020 => Key.Space,

        // 标点：GDK 的 ASCII 码点 → Win32 的 OEM 虚拟键码（数值完全不同，必须逐条）。
        0x02D => Key.OemMinus,          // '-'
        0x03D => Key.OemPlus,           // '='
        0x05B => Key.OemOpenBrackets,   // '['
        0x05D => Key.OemCloseBrackets,  // ']'
        0x05C => Key.OemBackslash,      // '\'
        0x03B => Key.OemSemicolon,      // ';'
        0x027 => Key.OemQuotes,         // '\''
        0x02C => Key.OemComma,          // ','
        0x02E => Key.OemPeriod,         // '.'
        0x02F => Key.OemQuestion,       // '/'
        0x060 => Key.OemTilde,          // '`'

        // 编辑与导航（0xFFxx 区间）
        0xFF08 => Key.Back,
        0xFF09 or 0xFE20 or 0xFF89 => Key.Tab, // Tab / ISO_Left_Tab / KP_Tab
        0xFF0D => Key.Return,
        0xFF13 => Key.Pause,
        0xFF14 => Key.Scroll,
        0xFF15 => Key.Snapshot,         // Sys_Req
        0xFF1B => Key.Escape,
        0xFF50 or 0xFF95 => Key.Home,
        0xFF51 or 0xFF96 => Key.Left,
        0xFF52 or 0xFF97 => Key.Up,
        0xFF53 or 0xFF98 => Key.Right,
        0xFF54 or 0xFF99 => Key.Down,
        0xFF55 or 0xFF9A => Key.Prior,
        0xFF56 or 0xFF9B => Key.Next,
        0xFF57 or 0xFF9C => Key.End,
        0xFF61 => Key.Snapshot,         // Print
        0xFF63 or 0xFF9E => Key.Insert,
        0xFF67 => Key.Apps,             // Menu
        0xFF7F => Key.NumLock,
        0xFFFF or 0xFF9F => Key.Delete,
        >= 0xFFBE and <= 0xFFE0 => (Key)(112 + (keyval - 0xFFBE)), // F1..F35 → VK_F1(112)..

        // 小键盘
        >= 0xFFB0 and <= 0xFFB9 => (Key)(96 + (keyval - 0xFFB0)),  // KP_0..KP_9 → VK_NUMPAD0..
        0xFFAA => Key.Multiply,
        0xFFAB => Key.Add,
        0xFFAC => Key.Separator,
        0xFFAD => Key.Subtract,
        0xFFAE => Key.Decimal,
        0xFFAF => Key.Divide,
        0xFF8D => Key.Return,           // KP_Enter

        // 修饰键的物理左右（keyval 与 Core 的 VK 取值一一对应）
        0xFFE1 => Key.LeftShift,
        0xFFE2 => Key.RightShift,
        0xFFE3 => Key.LeftCtrl,
        0xFFE4 => Key.RightCtrl,
        0xFFE5 => Key.Capital,          // Caps_Lock
        0xFFE7 => Key.LWin,             // Meta_L
        0xFFE8 => Key.RWin,             // Meta_R
        0xFFE9 => Key.LeftAlt,
        0xFFEA => Key.RightAlt,
        0xFFEB => Key.LWin,             // Super_L
        0xFFEC => Key.RWin,             // Super_R

        _ => Key.None,                  // 译不出不猜
    };

    /// <summary>
    /// GDK 的修饰键位 → <see cref="ModifierKeys"/>。语义与 GTK3 那份逐条一致
    /// （Mod1 = Alt、Mod4 = Super；macOS 上的 Command 是 Mod2，这里刻意不映射，
    /// 免得把 Linux 的 Num Lock 误报成 Cmd —— 拿不准就报 None）。
    ///
    /// <para>
    /// ⚠️ GDK 4.0 <b>把旧名改掉了</b>：<c>Mod1Mask</c> → <c>AltMask</c>、
    /// <c>Mod4Mask</c> → <c>SuperMask</c>（位值不变，只是换了标识符）。
    /// GTK3 那份仍用 <c>Mod1Mask</c>/<c>Mod4Mask</c>，两处写法不同但语义一一对应
    /// —— 改这张表时两边都要看一眼。
    /// </para>
    /// </summary>
    internal static ModifierKeys ToModifiers(Gdk.ModifierType state)
    {
        var result = ModifierKeys.None;
        if ((state & Gdk.ModifierType.ShiftMask) != 0) result |= ModifierKeys.Shift;
        if ((state & Gdk.ModifierType.ControlMask) != 0) result |= ModifierKeys.Ctrl;
        if ((state & Gdk.ModifierType.AltMask) != 0) result |= ModifierKeys.Alt;
        if ((state & Gdk.ModifierType.SuperMask) != 0) result |= ModifierKeys.Cmd;
        return result;
    }
}

/// <summary>
/// GTK4 侧的按键状态跟踪（进程一份）。与 GTK3 桥那份同构：GTK 没有"读系统键盘瞬时状态"
/// 的 API（GTK4 更是把 <c>GdkKeymap</c> 整个删掉了），所以只能由窗口 handler 在路由按键时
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

    /// <summary>窗口失焦 / 隐藏时清空 —— 否则"按住某键切走"会留下永远按着的幽灵键。</summary>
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
/// GTK4 的键盘状态查询（A 通道）。
///
/// <para>
/// <b>诚实的边界</b>：GTK4 删除了 <c>GdkKeymap</c>（GTK3 里唯一能直接查修饰键状态的入口），
/// 且从来没有"读系统键盘瞬时状态"的 API。所以本实现是<b>事件跟踪态</b>：
/// <see cref="IsKeyDown"/> 在"焦点在本应用的窗口内"期间准确，失焦即清零。
/// <see cref="IsSupported"/> 为 <c>true</c> 指的就是这套语义可用。
/// </para>
///
/// <para>
/// 与 GTK3 桥<b>刻意保持同一种精度</b>：那一边虽然还能查到修饰键的实时状态，
/// 但为了两个 GTK 桥行为一致（本仓最该避免的就是同族桥行为分裂）也没有用它。
/// </para>
/// </summary>
public sealed class KeyboardProvider : IKeyboardProvider
{
    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public bool IsKeyDown(Key key) => KeyboardState.IsDown(key);
}
