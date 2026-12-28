using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

// SetColorMode changes managed system colors. Existing HWNDs also need their
// native visual-style association and button painting/input modes refreshed.
// User colors and the final FlatStyle are preserved; embedded foreign HWNDs are not traversed.
internal static class NativeApplicationAppearance
{
    internal static void ApplyInitialTheme(IMxuiApplication app)
    {
        // Synchronous preference query, before any Form/Control constructor can cache its default colors.
        var variant = app.ActualThemeVariant;
#pragma warning disable WFO5001
        var mode = Equals(variant, ThemeVariant.Dark) ? SystemColorMode.Dark : SystemColorMode.Classic;
        if (Application.ColorMode != mode) Application.SetColorMode(mode);
#pragma warning restore WFO5001
    }
    internal static void InitializeWindow(nint window)
    {
        if (window == 0) return;
        var dark = Application.IsDarkModeEnabled && !SystemInformation.HighContrast &&
            OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);
        SetWindowTheme(window, dark ? "DarkMode_Explorer" : "Explorer", null);
        var enabled = dark ? 1 : 0;
        DwmSetWindowAttribute(window, 20, ref enabled, sizeof(int));
    }
    internal static void RefreshOpenWindows(bool colorModeChanged = false)
    {
        foreach (Form form in Application.OpenForms)
            if (form is BufferedForm && !form.IsDisposed) Refresh(form, colorModeChanged);
    }
    internal static void Refresh(Control root, bool colorModeChanged = false)
    {
        var dark = Application.IsDarkModeEnabled && !SystemInformation.HighContrast &&
            OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);
        void Visit(Control control)
        {
            if (control.IsDisposed) return;
            if (colorModeChanged && control is ButtonBase { FlatStyle: FlatStyle.Standard, Image: null, BackgroundImage: null } button)
            {
                // Standard buttons can switch between a native Win32 button in
                // dark mode and WinForms owner drawing in classic mode. SetColorMode
                // and SetWindowTheme do not update ButtonBase's UserPaint/UserMouse
                // flags. Use its public setter to run WinForms' own UpdateOwnerDraw,
                // including any necessary handle recreation, then restore the style.
                // Do not override mouse events or synthesize an extra Click.
                button.FlatStyle = FlatStyle.System;
                button.FlatStyle = FlatStyle.Standard;
            }
            if (control.IsHandleCreated)
            {
                SetWindowTheme(control.Handle, dark ? "DarkMode_Explorer" : "Explorer", null);
                if (control is Form)
                {
                    var enabled = dark ? 1 : 0;
                    DwmSetWindowAttribute(control.Handle, 20, ref enabled, sizeof(int));
                }
                // Invalidate() covers only the client area. ScrollableControl's
                // two scrollbars and their shared corner are nonclient pixels;
                // they otherwise retain the previous theme until a resize.
                // Queue both areas without forcing a synchronous/reentrant paint.
                if (!RedrawWindow(control.Handle, 0, 0,
                    RedrawInvalidate | RedrawErase | RedrawFrame | RedrawNoChildren))
                    control.Invalidate();
            }
            foreach (Control child in control.Controls) Visit(child);
        }
        Visit(root);
    }
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string app, string? ids);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    private const uint RedrawInvalidate = 0x0001, RedrawErase = 0x0004,
        RedrawNoChildren = 0x0040, RedrawFrame = 0x0400;
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RedrawWindow(nint window, nint rectangle, nint region, uint flags);
}
