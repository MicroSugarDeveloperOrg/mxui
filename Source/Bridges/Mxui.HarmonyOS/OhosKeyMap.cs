using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

// native_xcomponent_key_event.h. Translate physical keys, never synthesize IME text.
internal static class OhosKeyMap
{
    internal static Key Translate(int code) => code switch
    {
        10 => Key.MediaPlayPause, 11 => Key.MediaStop, 12 => Key.MediaNextTrack, 13 => Key.MediaPreviousTrack,
        16 => Key.VolumeUp, 17 => Key.VolumeDown, 22 => Key.VolumeMute,
        >= 2000 and <= 2009 => Key.D0 + (code - 2000),
        2012 => Key.Up, 2013 => Key.Down, 2014 => Key.Left, 2015 => Key.Right,
        >= 2017 and <= 2042 => Key.A + (code - 2017),
        2043 => Key.OemComma, 2044 => Key.OemPeriod, 2045 => Key.LeftAlt, 2046 => Key.RightAlt,
        2047 => Key.LeftShift, 2048 => Key.RightShift, 2049 => Key.Tab, 2050 => Key.Space,
        2016 or 2054 or 2119 => Key.Enter, 2055 => Key.Back, 2056 => Key.OemTilde,
        2057 => Key.OemMinus, 2058 or 2066 or 2120 => Key.OemPlus,
        2059 => Key.OemOpenBrackets, 2060 => Key.OemCloseBrackets, 2061 => Key.OemPipe,
        2062 => Key.OemSemicolon, 2063 => Key.OemQuotes, 2064 => Key.OemQuestion, 2067 => Key.Apps,
        2068 => Key.PageUp, 2069 => Key.PageDown, 2070 => Key.Escape, 2071 => Key.Delete,
        2072 => Key.LeftCtrl, 2073 => Key.RightCtrl, 2074 => Key.Capital, 2075 => Key.Scroll,
        2076 => Key.LWin, 2077 => Key.RWin, 2079 => Key.Snapshot, 2080 => Key.Pause,
        2081 => Key.Home, 2082 => Key.End, 2083 => Key.Insert,
        >= 2090 and <= 2101 => Key.F1 + (code - 2090),
        2102 => Key.NumLock,
        >= 2103 and <= 2112 => Key.NumPad0 + (code - 2103),
        2113 => Key.Divide, 2114 => Key.Multiply, 2115 => Key.Subtract, 2116 => Key.Add,
        2117 => Key.Decimal, 2118 => Key.Separator,
        _ => Key.None
    };

    internal static ModifierKeys Modifier(Key key) => key switch
    {
        Key.LeftCtrl or Key.RightCtrl => ModifierKeys.Ctrl,
        Key.LeftShift or Key.RightShift => ModifierKeys.Shift,
        Key.LeftAlt or Key.RightAlt => ModifierKeys.Alt,
        Key.LWin or Key.RWin => ModifierKeys.Cmd,
        _ => ModifierKeys.None
    };

    // ArkUI bit 3 is Fn, not the platform command modifier.
    internal static ModifierKeys FromNative(ulong flags) => (ModifierKeys)(flags & 7);
}
