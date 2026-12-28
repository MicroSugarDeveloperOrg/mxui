using System.Collections.Generic;
using Android.Views;
using MicroSugar.Mxui.Input;
using AKeycode = Android.Views.Keycode;
using AMetaKeyStates = Android.Views.MetaKeyStates;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 的 <c>Keycode</c> ↔ <see cref="Key"/> 换算。A 通道（<see cref="KeyboardProvider"/>）
/// 与 B 通道（<c>WindowHandler</c> 的按键路由）共用它，避免两份映射漂移
/// （与其余七桥同一条理由）。
///
/// <para>
/// <b>本桥必须查表</b>：Android 的 <c>Keycode</c> 是 <b>Linux 输入子系统（evdev）</b>那套编号
/// （<c>KEYCODE_A = 29</c>、<c>KEYCODE_1 = 8</c>、<c>KEYCODE_F1 = 131</c>），
/// 与 Win32 虚拟键码毫无对应关系。好在字母、数字、功能键、小键盘各自连号，可以算，
/// 其余逐条列出。
/// </para>
///
/// <para>
/// 译不出的码返回 <see cref="Key.None"/>，不猜 —— 这条对 Android 尤其重要：
/// 它有 340 个 <c>Keycode</c>，其中一大半是遥控器（<c>ChannelUp</c>）、
/// 手柄（<c>ButtonA</c>）、手机键盘（<c>Pound</c>）、系统导航（<c>Back</c>/<c>Home</c>）——
/// 那些都不是"键盘按键"，框架不该假装认识。
/// </para>
/// </summary>
internal static class AndroidKeyMap
{
    /// <summary><c>Keycode</c> → <see cref="Key"/>。译不出返回 <see cref="Key.None"/>。</summary>
    internal static Key ToKey(AKeycode keyCode) => keyCode switch
    {
        // 字母：KEYCODE_A(29)..KEYCODE_Z(54) 连续，映射到 VK_A(65)..VK_Z(90)。
        >= AKeycode.A and <= AKeycode.Z
            => (Key)((int)keyCode - (int)AKeycode.A + (int)Key.A),

        // 主键盘数字：KEYCODE_0(7)..KEYCODE_9(16) 连续，映射到 VK_0(48)..VK_9(57)。
        >= AKeycode.Num0 and <= AKeycode.Num9
            => (Key)((int)keyCode - (int)AKeycode.Num0 + (int)Key.D0),

        // 小键盘：KEYCODE_NUMPAD_0(144)..KEYCODE_NUMPAD_9(153) 连续，映射到 VK_NUMPAD0(96)..。
        >= AKeycode.Numpad0 and <= AKeycode.Numpad9
            => (Key)((int)keyCode - (int)AKeycode.Numpad0 + (int)Key.NumPad0),

        // 功能键：KEYCODE_F1(131)..KEYCODE_F12(142) 连续，映射到 VK_F1(112)..VK_F12(123)。
        >= AKeycode.F1 and <= AKeycode.F12
            => (Key)((int)keyCode - (int)AKeycode.F1 + (int)Key.F1),

        // 编辑与导航
        AKeycode.Enter => Key.Return,
        AKeycode.NumpadEnter => Key.Return,
        AKeycode.Escape => Key.Escape,
        AKeycode.Del => Key.Back,               // KEYCODE_DEL 是退格键（名字有误导性，AOSP 原文如此）
        AKeycode.ForwardDel => Key.Delete,      // 这才是"删除光标后的字符"
        AKeycode.Tab => Key.Tab,
        AKeycode.Space => Key.Space,
        AKeycode.Insert => Key.Insert,
        AKeycode.MoveHome => Key.Home,          // KEYCODE_MOVE_HOME(122) 是 Home 键
        AKeycode.MoveEnd => Key.End,
        AKeycode.PageUp => Key.Prior,
        AKeycode.PageDown => Key.Next,
        AKeycode.DpadLeft => Key.Left,
        AKeycode.DpadRight => Key.Right,
        AKeycode.DpadUp => Key.Up,
        AKeycode.DpadDown => Key.Down,
        // KEYCODE_DPAD_CENTER 是遥控器/手柄上的"确认"，Android 自己在
        // KeyCharacterMap 里就把它映射成 '\n'（等同 ENTER 激活）。照此归到 Return。
        AKeycode.DpadCenter => Key.Return,

        // 符号键（按 ANSI 位置归到对应的 OEM 键上）
        AKeycode.Minus => Key.OemMinus,
        AKeycode.Equals => Key.OemPlus,
        AKeycode.LeftBracket => Key.OemOpenBrackets,
        AKeycode.RightBracket => Key.OemCloseBrackets,
        AKeycode.Backslash => Key.OemBackslash,
        AKeycode.Semicolon => Key.OemSemicolon,
        AKeycode.Apostrophe => Key.OemQuotes,
        AKeycode.Grave => Key.OemTilde,
        AKeycode.Comma => Key.OemComma,
        AKeycode.Period => Key.OemPeriod,
        AKeycode.Slash => Key.OemQuestion,

        // 状态键
        AKeycode.CapsLock => Key.Capital,
        AKeycode.NumLock => Key.NumLock,
        AKeycode.ScrollLock => Key.Scroll,
        AKeycode.Sysrq => Key.Snapshot,
        AKeycode.Break => Key.Pause,

        // 小键盘的运算符
        AKeycode.NumpadDot => Key.Decimal,
        AKeycode.NumpadDivide => Key.Divide,
        AKeycode.NumpadMultiply => Key.Multiply,
        AKeycode.NumpadSubtract => Key.Subtract,
        AKeycode.NumpadAdd => Key.Add,
        AKeycode.NumpadEquals => Key.OemPlus,
        // 电话键盘上的 '*' / '+'：语义上就是乘法与加法，归到同一批键。
        AKeycode.Star => Key.Multiply,
        AKeycode.Plus => Key.Add,

        // 修饰键的物理左右
        AKeycode.ShiftLeft => Key.LeftShift,
        AKeycode.ShiftRight => Key.RightShift,
        AKeycode.CtrlLeft => Key.LeftCtrl,
        AKeycode.CtrlRight => Key.RightCtrl,
        AKeycode.AltLeft => Key.LeftAlt,
        AKeycode.AltRight => Key.RightAlt,
        // KEYCODE_META_* 是 Windows/Command 键（Android 沿用 X11 的 "Meta" 叫法）。
        // 与 macOS 桥把 Command 归到 LWin/RWin 同一个落点（VK_LWIN/VK_RWIN 是框架里
        // "位置型的系统键"那一对）。
        AKeycode.MetaLeft => Key.LWin,
        AKeycode.MetaRight => Key.RWin,

        // 应用与媒体
        AKeycode.Menu => Key.Apps,
        AKeycode.Search => Key.BrowserSearch,
        AKeycode.VolumeUp => Key.VolumeUp,
        AKeycode.VolumeDown => Key.VolumeDown,
        AKeycode.VolumeMute => Key.VolumeMute,
        AKeycode.MediaPlayPause => Key.MediaPlayPause,
        AKeycode.MediaNext => Key.MediaNextTrack,
        AKeycode.MediaPrevious => Key.MediaPreviousTrack,
        AKeycode.MediaStop => Key.MediaStop,

        // 刻意不映射（都在 Keycode 里，但都不是"键盘按键"）：
        //   Back(4) / Home(3) —— 系统导航键，由平台自己管（宿主在 OnBackPressed 里处理）；
        //   Pound(18) / At(77) / Sym / SwitchCharset —— 手机键盘与输入法专用；
        //   Function / Power / Camera / 各类 Button* / Channel* / Zoom* —— 遥控器与手柄。
        _ => Key.None,
    };

    /// <summary>
    /// <c>MetaState</c> → <see cref="ModifierKeys"/>。
    ///
    /// <para>
    /// <b>Cmd 的判据（本条比其它桥写得更清楚，是 Android 逼出来的）</b>：
    /// <see cref="ModifierKeys.Cmd"/> 表达的是"<b>本平台的主命令修饰键</b>" ——
    /// macOS 是 Command、GTK 是 Super、Android 是 Meta；
    /// 而 Windows 上主命令键是 Ctrl（已单独表达），Win 键有自己的系统语义，
    /// 所以 WinForms / WinUI / Wasm 三桥刻意不把 Win 键报成 Cmd。这不是不一致，
    /// 是同一条规则在各平台上的不同结果。
    /// </para>
    /// </summary>
    internal static ModifierKeys ToModifiers(AMetaKeyStates metaState)
    {
        var result = ModifierKeys.None;
        if ((metaState & AMetaKeyStates.ShiftOn) != 0) result |= ModifierKeys.Shift;
        if ((metaState & AMetaKeyStates.CtrlOn) != 0) result |= ModifierKeys.Ctrl;
        if ((metaState & AMetaKeyStates.AltOn) != 0) result |= ModifierKeys.Alt;
        if ((metaState & AMetaKeyStates.MetaOn) != 0) result |= ModifierKeys.Cmd;
        // CapsLockOn / NumLockOn / ScrollLockOn 刻意不映射：它们是"锁定态"而不是"按着"。
        return result;
    }
}

/// <summary>
/// Android 侧的按键状态跟踪（进程一份）。与 GTK3 / GTK4 / Wasm / iOS 桥那份同构。
/// <c>static</c> 的理由是"同一时刻只有一把键盘"，多窗口共享同一份状态。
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
    /// 清空。Activity 失去焦点 / 销毁时调用 —— 否则"按住某键切走"会留下永远按着的幽灵键
    /// （Android 上尤其容易：切到别的应用时按键抬起事件根本不会送到本进程）。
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
/// Android 的键盘状态查询（A 通道）。
///
/// <para>
/// <b>事件跟踪态</b>，与 GTK3 / GTK4 / Wasm / iOS 桥同一形态：Android 没有
/// "读系统键盘瞬时状态"的 API（<c>KeyEvent</c> 只描述某一次事件，
/// <c>KeyCharacterMap</c> 也不提供状态查询）。所以本实现只回答
/// "<b>本应用收到过按下、且还没收到抬起</b>的那些键"。
/// </para>
///
/// <para>
/// <b>有效范围因而与 B 通道完全一致</b>：宿主继承 <see cref="MxuiActivity"/> 或自行转发 <c>DispatchKeyEvent</c>
/// 且本应用是前台期间（见 <see cref="AndroidKeyNotifications"/>）。
/// <see cref="IsSupported"/> 报 <c>true</c> 指的就是这套语义可用，
/// 不是"和 macOS 桥一样能读全局键盘"。
/// </para>
/// </summary>
public sealed partial class KeyboardProvider : IKeyboardProvider
{
    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public bool IsKeyDown(Key key) => KeyboardState.IsDown(key);
}
