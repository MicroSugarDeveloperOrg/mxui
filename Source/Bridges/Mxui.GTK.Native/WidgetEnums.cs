namespace MicroSugar.Mxui.GTK.Native.Gtk
{
    internal static class StyleProviderPriority { internal const uint Application = 600; }
    internal enum Align { Fill, Start, End, Center, Baseline }
    internal enum ShadowType { None }
    internal enum PolicyType { Always, Automatic, Never, External }
    internal enum PositionType { Left, Right, Top, Bottom }
    internal enum TextDirection { None, Ltr, Rtl }
    internal enum WindowPosition { None, Center, Mouse, CenterAlways, CenterOnParent }
    internal enum ResponseType { None = -1, Reject = -2, Accept = -3, DeleteEvent = -4, Ok = -5, Cancel = -6, Close = -7, Yes = -8, No = -9, Apply = -10, Help = -11 }
    internal enum InputPurpose { FreeForm, Alpha, Digits, Number, Phone, Url, Email, Name, Password, Pin }
}

namespace MicroSugar.Mxui.GTK.Native.Gdk
{
    internal enum ScrollDirection { Up, Down, Left, Right, Smooth }
    internal enum EventType
    {
        Motion = 3, ButtonPress = 4, Leave = 11, ProximityIn = 20, ProximityOut = 21, Scroll = 31,
        TouchBegin = 37, TouchpadSwipe = 41, TouchpadPinch = 42, PadGroupMode = 47
    }
    [System.Flags]
    internal enum FrameClockPhase { Layout = 1 << 3 }
    [System.Flags]
    internal enum EventMask
    {
        PointerMotionMask = 1 << 2, ButtonPressMask = 1 << 8, ButtonReleaseMask = 1 << 9,
        KeyPressMask = 1 << 10, KeyReleaseMask = 1 << 11, EnterNotifyMask = 1 << 12, LeaveNotifyMask = 1 << 13, FocusChangeMask = 1 << 14,
        ScrollMask = 1 << 21, SmoothScrollMask = 1 << 23, TouchpadGestureMask = 1 << 24
    }
    [System.Flags]
    internal enum ModifierType { ShiftMask = 1, ControlMask = 4, Mod1Mask = 8, Button1Mask = 256, Mod4Mask = 64 }
    internal enum WindowEdge { NorthWest, North, NorthEast, West, East, SouthWest, South, SouthEast }
    [System.Flags]
    internal enum WindowHints { MinSize = 2, MaxSize = 4 }
    [System.Flags]
    internal enum WindowState { Withdrawn = 1, Iconified = 2, Maximized = 4, Fullscreen = 16, Focused = 128 }
    internal enum WindowTypeHint { Normal, Dialog, Menu, Toolbar, Splashscreen, Utility, Dock, Desktop, Dnd = 13 }
}
