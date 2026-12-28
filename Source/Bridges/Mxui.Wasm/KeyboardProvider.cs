using System.Text.Json;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Wasm;

namespace MicroSugar.Mxui;

// Key 映射与 KeyboardProvider 放同一文件：映射表只服务键盘这一件事，
// KeyboardProvider（A 通道）与 WindowHandler（B 通道）共用它，避免两份映射漂移。

/// <summary>
/// DOM <c>KeyboardEvent.code</c> → <see cref="Key"/> 的映射，及事件载荷解析。
///
/// <para>
/// <b>基准选 <c>code</c> 而不是 <c>key</c></b>：code 是布局无关的物理键位
/// （"KeyA" 永远是 QWERTY 的 A 位），key 随输入法 / 布局变（中文输入法下 key 可能是
/// 拼音字母或组合结果）—— 框架的按键语义是物理键位，与 <see cref="Key"/> 的
/// Win32 VK 对齐立场一致。译不出的 code 返回 <see cref="Key.None"/>，不猜。
/// </para>
/// </summary>
internal static class WasmKeyMap
{
    /// <summary>解析 mxui.js 缓存的键盘载荷。解析失败返回 false（回调方直接放弃本次事件）。</summary>
    internal static bool TryParse(string? json, out Key key, out ModifierKeys modifiers, out bool isRepeat)
        => TryParse(json, out key, out modifiers, out isRepeat, out _, out _);

    internal static bool TryParse(string? json, out Key key, out ModifierKeys modifiers, out bool isRepeat,
        out bool isComposing, out bool handled)
    {
        key = Key.None;
        modifiers = ModifierKeys.None;
        isRepeat = false;
        isComposing = handled = false;
        if (string.IsNullOrEmpty(json)) return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            key = Map(root.GetProperty("code").GetString());
            isRepeat = root.TryGetProperty("repeat", out var r) && r.GetBoolean();
            isComposing = root.TryGetProperty("isComposing", out var c) && c.GetBoolean();
            handled = root.TryGetProperty("defaultPrevented", out var h) && h.GetBoolean();

            if (root.TryGetProperty("ctrlKey", out var ctrl) && ctrl.GetBoolean()) modifiers |= ModifierKeys.Ctrl;
            if (root.TryGetProperty("shiftKey", out var shift) && shift.GetBoolean()) modifiers |= ModifierKeys.Shift;
            if (root.TryGetProperty("altKey", out var alt) && alt.GetBoolean()) modifiers |= ModifierKeys.Alt;
            if (root.TryGetProperty("metaKey", out var meta) && meta.GetBoolean()) modifiers |= ModifierKeys.Cmd;
            return true;
        }
        catch
        {
            // 载荷格式坏了属于桥接缺陷，但在这里抛只会把 JS 事件循环炸掉 ——
            // 丢事件比炸运行时可取，与指针载荷的解析同姿态。
            return false;
        }
    }

    /// <summary>KeyboardEvent.code → <see cref="Key"/>。译不出返回 <see cref="Key.None"/>。</summary>
    internal static Key Map(string? code) => code switch
    {
        // 字母与数字：code 有固定格式，直接切片，不必写 36 行表。
        string s when s.Length == 4 && s.StartsWith("Key") && s[3] is >= 'A' and <= 'Z'
            => (Key)s[3],                                   // "KeyA" 的 'A' = 65 = Key.A
        string s when s.Length == 6 && s.StartsWith("Digit") && s[5] is >= '0' and <= '9'
            => (Key)('0' + (s[5] - '0')),                   // "Digit0" → 0x30 = Key.D0
        string s when s.Length == 7 && s.StartsWith("Numpad") && s[6] is >= '0' and <= '9'
            => (Key)(96 + (s[6] - '0')),                    // "Numpad0" → VK_NUMPAD0

        // 功能键："F1".."F24"
        string s when s.Length is 2 or 3 && s[0] == 'F' && int.TryParse(s[1..], out var f) && f is >= 1 and <= 24
            => (Key)(111 + f),                              // VK_F1 = 0x70

        // 修饰键
        "ShiftLeft" => Key.LeftShift,
        "ShiftRight" => Key.RightShift,
        "ControlLeft" => Key.LeftCtrl,
        "ControlRight" => Key.RightCtrl,
        "AltLeft" => Key.LeftAlt,
        "AltRight" => Key.RightAlt,
        "MetaLeft" => Key.LWin,
        "MetaRight" => Key.RWin,

        // 编辑与导航
        "Enter" or "NumpadEnter" => Key.Return,
        "Backspace" => Key.Back,
        "Tab" => Key.Tab,
        "Escape" => Key.Escape,
        "Space" => Key.Space,
        "ArrowLeft" => Key.Left,
        "ArrowUp" => Key.Up,
        "ArrowRight" => Key.Right,
        "ArrowDown" => Key.Down,
        "Insert" => Key.Insert,
        "Delete" => Key.Delete,
        "Home" => Key.Home,
        "End" => Key.End,
        "PageUp" => Key.Prior,
        "PageDown" => Key.Next,
        "CapsLock" => Key.Capital,
        "NumLock" => Key.NumLock,
        "ScrollLock" => Key.Scroll,
        "Pause" => Key.Pause,
        "PrintScreen" => Key.Snapshot,
        "ContextMenu" => Key.Apps,

        // 小键盘运算符
        "NumpadMultiply" => Key.Multiply,
        "NumpadAdd" => Key.Add,
        "NumpadSubtract" => Key.Subtract,
        "NumpadDivide" => Key.Divide,
        "NumpadDecimal" => Key.Decimal,
        "NumpadSeparator" => Key.Separator,

        // US 布局 OEM 键位
        "Semicolon" => Key.OemSemicolon,
        "Equal" => Key.OemPlus,
        "Comma" => Key.OemComma,
        "Minus" => Key.OemMinus,
        "Period" => Key.OemPeriod,
        "Slash" => Key.OemQuestion,
        "Backquote" => Key.OemTilde,
        "BracketLeft" => Key.OemOpenBrackets,
        "Backslash" => Key.OemBackslash,
        "BracketRight" => Key.OemCloseBrackets,
        "Quote" => Key.OemQuotes,

        // 媒体 / 浏览器 / 音量
        "MediaTrackNext" => Key.MediaNextTrack,
        "MediaTrackPrevious" => Key.MediaPreviousTrack,
        "MediaPlayPause" => Key.MediaPlayPause,
        "MediaStop" => Key.MediaStop,
        "VolumeMute" => Key.VolumeMute,
        "VolumeDown" => Key.VolumeDown,
        "VolumeUp" => Key.VolumeUp,
        "BrowserBack" => Key.BrowserBack,
        "BrowserForward" => Key.BrowserForward,
        "BrowserRefresh" => Key.BrowserRefresh,
        "BrowserStop" => Key.BrowserStop,
        "BrowserSearch" => Key.BrowserSearch,
        "BrowserFavorites" => Key.BrowserFavorites,
        "BrowserHome" => Key.BrowserHome,
        "LaunchMail" => Key.LaunchMail,

        _ => Key.None, // 译不出不猜：IME 组合键、非 US 布局的 OEM 位等
    };
}

/// <summary>
/// Wasm 的键盘状态查询（A 通道）。
///
/// <para>
/// <b>诚实的边界</b>：浏览器没有"读系统键盘瞬时状态"的 API —— 键盘事件只在页面聚焦时
/// 到达。所以本实现是<b>事件跟踪态</b>（keydown 加入、keyup 移除、页面 blur 清零）：
/// <see cref="IsKeyDown"/> 只在页面聚焦期间准确；切走标签页再回来，按住的状态已被
/// blur 清掉（宁可漏报"还按着"，也不留一个永远按不下来的幽灵键）。这是浏览器即
/// OS 边界下的最大诚实，<see cref="IKeyboardProvider.IsSupported"/> 为 <c>true</c>
/// 指的就是"这套跟踪语义可用"。
/// </para>
/// </summary>
public sealed class KeyboardProvider : IKeyboardProvider
{
    // 状态只在 UI 线程读写（事件回调也来自 UI 线程），不需要锁。
    readonly HashSet<Key> _pressed = new();

    int _keydownHandle;
    int _keyupHandle;
    int _blurHandle;
    Action? _onKeyDown;
    Action? _onKeyUp;
    Action? _onBlur;

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public bool IsKeyDown(Key key)
    {
        EnsureSubscribed();
        return _pressed.Contains(key);
    }

    void EnsureSubscribed()
    {
        if (_keydownHandle != 0) return;

        // 委托字段持有引用：JSMarshalAs 出的代理不保证相同引用，句柄式移除要求
        // 注册与移除期间同一个 C# 对象活着（见 WindowHandler 对 onWindow 的同款注释）。
        _onKeyDown = OnKeyDown;
        _onKeyUp = OnKeyUp;
        _onBlur = OnBlur;

        _keydownHandle = DomApiInterop.OnKeyboardEvent("keydown", _onKeyDown);
        _keyupHandle = DomApiInterop.OnKeyboardEvent("keyup", _onKeyUp);
        _blurHandle = DomApiInterop.OnWindow("blur", _onBlur);
    }

    void OnKeyDown()
    {
        if (!WasmKeyMap.TryParse(DomApiInterop.GetLastKeyboardData(), out var key, out _, out _)) return;
        if (key != Key.None) _pressed.Add(key);
    }

    void OnKeyUp()
    {
        if (!WasmKeyMap.TryParse(DomApiInterop.GetLastKeyboardData(), out var key, out _, out _)) return;
        _pressed.Remove(key);
    }

    void OnBlur()
    {
        // 按住的键收不到 keyup 了：全清，防幽灵键。
        _pressed.Clear();
        DomApiInterop.ClearKeyboardState();
    }
}
