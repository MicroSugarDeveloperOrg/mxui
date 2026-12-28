using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformPreferences;

// GTK's prefer-dark setting affects CSD/widgets, not the Win32 non-client frame.
// Per-window ownership also covers secondary windows and re-created GDK surfaces.
internal sealed class GtkWindowsCaptionTheme : IDisposable
{
    private readonly NativeApplicationThemeSession _session;
    internal GtkWindowsCaptionTheme(IMxuiApplication app, int majorVersion, Func<nint> surface)
    {
        _session = new(app, variant =>
        {
            var native = surface();
            if (native == 0) return;
            var window = majorVersion == 3 ? Gtk3Window(native) : Gtk4Window(native);
            WindowsCaptionAppearance.Apply(window, Equals(variant, ThemeVariant.Dark));
        });
    }
    internal void Refresh() => _session.Refresh();
    public void Dispose() => _session.Dispose();
    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_win32_window_get_handle", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint Gtk3Window(nint surface);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gdk_win32_surface_get_handle", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint Gtk4Window(nint surface);
}
