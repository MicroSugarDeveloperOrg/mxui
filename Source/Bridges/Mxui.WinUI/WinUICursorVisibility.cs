using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// Standard hidden cursor (CursorShape.None) for WinUI: InputSystemCursorShape has no hidden shape and the resource
/// cursors cannot be created from a library, so the Win32 display counter of the UI thread hides it. Each owner hides
/// at most once and restores exactly once (shape change, pointer leaving the element, or disposal).
/// </summary>
internal static partial class WinUICursorVisibility
{
    [LibraryImport("user32.dll")]
    private static partial int ShowCursor([MarshalAs(UnmanagedType.Bool)] bool show);

    internal static void Set(ref bool hidden, bool hide)
    {
        if (hidden == hide) return;
        hidden = hide;
        ShowCursor(!hide);
    }
}
