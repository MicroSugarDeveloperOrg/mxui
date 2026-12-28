using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinUI;

internal static class NativeCaptionButtonState
{
    internal static void Apply(nint window, WindowCaptionButtons enabled, WindowCaptionButtons visible)
    {
        var menu = GetSystemMenu(window, false);
        if (menu != 0) EnableMenuItem(menu, 0xF060, (enabled & WindowCaptionButtons.Close) != 0 ? 0u : 1u);
        var current = User32Interop.GetWindowLongPtr(window, -16);
        var next = current & ~(0x10000 | 0x20000);
        if ((visible & WindowCaptionButtons.Maximize) != 0) next |= 0x10000;
        if ((visible & WindowCaptionButtons.Minimize) != 0) next |= 0x20000;
        // Closing is a system-menu capability; Windows does not expose an
        // independent native close-button visibility flag. Do not remove the caption.
        if (next != current) { User32Interop.SetWindowLongPtr(window, -16, next); User32Interop.RefreshFrame(window); }
    }
    [DllImport("user32.dll")] private static extern nint GetSystemMenu(nint window, [MarshalAs(UnmanagedType.Bool)] bool revert);
    [DllImport("user32.dll")] private static extern uint EnableMenuItem(nint menu, uint item, uint flags);
}
