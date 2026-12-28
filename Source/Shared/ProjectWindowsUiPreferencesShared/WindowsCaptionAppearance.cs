using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformPreferences;

internal static class WindowsCaptionAppearance
{
    internal static void Apply(nint window, bool dark)
    {
        if (window == 0 || !System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)) return;
        var enabled = dark && WindowsUiPreferenceReader.Read().ForcedColors != true ? 1 : 0;
        SetWindowTheme(window, enabled != 0 ? "DarkMode_Explorer" : "Explorer", null);
        DwmSetWindowAttribute(window, 20, ref enabled, sizeof(int));
        // Non-client rendering otherwise waits for activation or a size change.
        RedrawWindow(window, 0, 0, 0x0001 | 0x0400 | 0x0100);
    }
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(nint window, string application, string? idList);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RedrawWindow(nint window, nint rect, nint region, uint flags);
}

