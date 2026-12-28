using System.Collections.Generic;
using MicroSugar.Mxui.Input;

// ⚠️ 命名空间必须与桥里其它文件完全一致（MicroSugar.Mxui.GTK，大写 TK）。
// 写成 MicroSugar.Mxui.Gtk 会**新建一个命名空间**，从此本程序集里所有 `Gtk.XXX`
// 都会被解析到它而不是全局的 Gtk —— 整个桥一次性报几十条 "Widget/Window/CssProvider
// does not exist in the namespace MicroSugar.Mxui.Gtk"。这正是之前
// "Screen 撞 System.Windows.Forms.Screen" 的同一型陷阱：遮蔽是静默的，只有编译期才炸。
//
// ⚠️ 本文件**刻意不 using Gtk**：Gtk# 自带一个 `Gtk.Key` 枚举（GDK 键值那套），
// 与框架的 `MicroSugar.Mxui.Input.Key` 同名 —— 一起进作用域会让每个 `Key` 都变成
// CS0104 二义性。这里只需要 `Gdk.ModifierType`，走全名即可。
namespace MicroSugar.Mxui.GTK;

/// <summary>
/// GDK 键值（<c>Gdk.Key</c> / <c>keyval</c>）↔ <see cref="Key"/> 的换算。
/// A 通道（<see cref="KeyboardProvider"/>）与 B 通道（<c>WindowHandler</c> 的按键事件）
/// 共用它 —— 两张表分开写必然漂移。
///
/// <para>
/// <b>GDK 的键位与 Win32 虚拟键码不是一套东西</b>（这一点与 WinForms 桥相反）：
/// 可打印字符的 keyval 就是 <b>Unicode 码点</b>（<c>Gdk.Key.a</c> = 97），
/// 而 Core 的 <see cref="Key"/> 对齐的是 Win32 VK（<c>Key.A</c> = 65）。
/// 所以字母要减 32、数字因为 ASCII 与 VK 恰好同值而可以直接过；
/// 功能键 / 方向键 / 修饰键这些 keyval 落在 <c>0xFFxx</c> 区间，只能逐条对应。
/// </para>
///
/// <para>
/// <b>大小写不参与映射</b>：GDK 报的 keyval 是"未加 Shift 的那个字符"
/// （按 Shift+A 得到的是 <c>Gdk.Key.a</c> + <c>ShiftMask</c>，不是 <c>Gdk.Key.A</c>）——
/// 与 Core "按键身份与修饰键分开表达"的立场天然一致，不需要按 Shift 做大小写换算。
/// 译不出的 keyval 返回 <see cref="Key.None"/>，不猜。
/// </para>
/// </summary>
internal static class GtkKeyMap
{
    /// <summary>keyval → <see cref="Key"/>。译不出返回 <see cref="Key.None"/>。</summary>
    internal static Key ToKey(uint keyval) => keyval switch
    {
        // 可打印 ASCII：字母 keyval 是小写码点，Core 要的是大写（VK 那一套）。
        0x061 or 0x062 or 0x063 or 0x064 or 0x065 or 0x066 or 0x067 or 0x068 or 0x069
            or 0x06A or 0x06B or 0x06C or 0x06D or 0x06E or 0x06F or 0x070 or 0x071
            or 0x072 or 0x073 or 0x074 or 0x075 or 0x076 or 0x077 or 0x078 or 0x079 or 0x07A
            => (Key)(keyval - 0x20),                                       // 'a'(97) → 65 = Key.A

        // 数字：ASCII '0'..'9' = 0x30..0x39，与 VK_0..VK_9 同值，可直接过。
        >= 0x030 and <= 0x039 => (Key)keyval,

        // 空格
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
        >= 0xFFB0 and <= 0xFFB9 => (Key)(96 + (keyval - 0xFFB0)),   // KP_0..KP_9 → VK_NUMPAD0..
        0xFFAA => Key.Multiply,
        0xFFAB => Key.Add,
        0xFFAC => Key.Separator,
        0xFFAD => Key.Subtract,
        0xFFAE => Key.Decimal,
        0xFFAF => Key.Divide,
        0xFF8D => Key.Return,           // KP_Enter

        // 修饰键的物理左右：GDK 的 keyval 与 Core 的 VK 取值恰好一一对应
        //（0xFFE1..0xFFEA）。Super 归到 Windows 键位 —— Core 没有专门的 Super。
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

        _ => Key.None,                  // 译不出不猜：死键、组合键、非 US 布局的字符键
    };

    /// <summary>
    /// GDK 的修饰键位 → <see cref="ModifierKeys"/>。
    ///
    /// <para>
    /// <b>Mod4 → Cmd</b>：X11 惯例里 Mod1 = Alt、Mod4 = Super（Windows 键 / macOS Command）。
    /// ⚠️ GTK 在 macOS 上把 Command 映射到 <b>Mod2</b>（X11 里 Mod2 是 Num Lock），
    /// 这里<b>不</b>把 Mod2 当 Cmd —— 那会让 Linux 上的小键盘锁定状态被误报成 Cmd。
    /// macOS + GTK 组合下 Cmd 会报 <see cref="ModifierKeys.None"/>，
    /// 这是"拿不准就报 None、不猜"的既定立场在本平台的体现。
    /// </para>
    /// </summary>
    internal static ModifierKeys ToModifiers(Native.Gdk.ModifierType state)
    {
        var result = ModifierKeys.None;
        if ((state & Native.Gdk.ModifierType.ShiftMask) != 0) result |= ModifierKeys.Shift;
        if ((state & Native.Gdk.ModifierType.ControlMask) != 0) result |= ModifierKeys.Ctrl;
        if ((state & Native.Gdk.ModifierType.Mod1Mask) != 0) result |= ModifierKeys.Alt;
        if ((state & Native.Gdk.ModifierType.Mod4Mask) != 0) result |= ModifierKeys.Cmd;
        return result;
    }
}

/// <summary>
/// GTK 侧的按键状态跟踪（进程一份）。
///
/// <para>
/// <b>为什么需要跟踪而不是直接问 GTK</b>：GTK3 只能直接查到<b>修饰键</b>的状态
/// （<c>Gdk.Keymap</c> 的 modifier state），普通键没有"此刻按着没有"的 API。
/// 所以这里维护一份 keydown 加入 / keyup 移除的状态，与 Wasm 桥的跟踪态同构
/// （那边的理由是浏览器没这个 API，这边的理由是 GTK 没这个 API —— 结论一样）。
/// </para>
///
/// <para>
/// <b>由窗口 handler 喂</b>：按键事件只到窗口，而 provider 是应用级对象，
/// 所以 <c>WindowHandler</c> 在路由按键的同时往这里记一笔 —— 这也是为什么它必须是
/// <c>static</c>（多窗口共享同一份"键盘态"：同一时刻只有一把键盘）。
/// </para>
///
/// <para>
/// <b>加锁的理由</b>：GTK 的事件都在主线程，但 A 通道是<b>应用可调用的公共接口</b>，
/// 它可能被后台线程调用（"后台任务想知道用户按没按住 Ctrl"是正当用法）。
/// 锁只在读写那一瞬持有，成本可以忽略。
/// </para>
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
    /// 全部清空。调用时机是"本应用的所有窗口都不再收到按键"：
    /// 窗口失焦（<c>FocusOutEvent</c>）与窗口隐藏 —— 前者是主路径，后者兜底
    /// （隐藏时平台可能不再发 key-release，留着会变成幽灵键）。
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
/// GTK3 的键盘状态查询（A 通道）。
///
/// <para>
/// <b>诚实的边界</b>（与 Wasm 桥同一条）：GTK 没有"读系统键盘瞬时状态"的 API，
/// 按键事件只在<b>本应用的窗口持有焦点</b>时到达。所以本实现是<b>事件跟踪态</b>
/// （见 <see cref="KeyboardState"/>）：<see cref="IsKeyDown"/> 在"焦点在本应用内"期间准确；
/// 窗口失焦时状态被清掉（宁可漏报"还按着"，也不留一个永远按不下来的幽灵键）。
/// </para>
///
/// <para>
/// GTK3 确实能直接查到<b>修饰键</b>的实时状态（<c>Gdk.Keymap.Default</c> 的 modifier state），
/// 但这里<b>刻意不用</b>那一条：① 它只覆盖修饰键，"这个键按着没有"会变成
/// "修饰键准、普通键靠跟踪"两种精度混在一个方法里，调用方无从判断；
/// ② 与 GTK4 桥（<c>GdkKeymap</c> 已被删除，只能跟踪）保持同一套语义 ——
/// 两个 GTK 桥行为不一致是本仓最该避免的事。
/// </para>
/// </summary>
public sealed class KeyboardProvider : IKeyboardProvider
{
    /// <inheritdoc />
    /// <remarks>
    /// <c>true</c> 指的就是"这套跟踪语义可用"，不代表能读系统级的全局键态
    /// （那只有 WinForms / macOS 桥做得到）。
    /// </remarks>
    public bool IsSupported => true;

    /// <inheritdoc />
    public bool IsKeyDown(Key key) => KeyboardState.IsDown(key);
}
