using System.Runtime.InteropServices;
namespace MicroSugar.Mxui.WinUI.Extensions;

internal partial class WinRTInterops
{
    [LibraryImport("User32.dll", SetLastError = true)]
    public static partial int GetDpiForWindow(nint hwnd);
}
