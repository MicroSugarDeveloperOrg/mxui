using System;

namespace MicroSugar.Mxui.GTK.Native;

// GtkSettings is borrowed from the default display for this application lifetime.
internal sealed unsafe class Settings : IDisposable
{
    private const string Theme = "gtk-theme-name";
    private const string Dark = "gtk-application-prefer-dark-theme";
    private readonly IntPtr settings;
    private UIntPtr themeId, darkId;

    internal Settings()
    {
        GtkThread.Check();
        settings = Abi.gtk_settings_get_default();
        if (settings == IntPtr.Zero) throw new InvalidOperationException("No default GTK settings.");
    }

    internal void Observe(Action changed)
    {
        GtkThread.Check();
        Dispose();
        var observer = new Callbacks.Operation((_, _) => changed(), e => System.Diagnostics.Trace.TraceError(e.ToString()));
        themeId = Callbacks.ConnectNotify(settings, Theme, observer);
        try { darkId = Callbacks.ConnectNotify(settings, Dark, observer); }
        catch { Dispose(); throw; }
    }

    internal static void SetProgramClass(string name)
    {
        fixed (byte* p = Utf8.Terminated(name)) Abi.gdk_set_program_class((IntPtr)p);
    }

    internal static void SetProgramName(string name)
    {
        fixed (byte* p = Utf8.Terminated(name)) Abi.g_set_prgname((IntPtr)p);
    }

    // GValue contains GType and two unions of up to 64 bits. Initialize with
    // fundamental G_TYPE_STRING / G_TYPE_BOOLEAN and release any copied string.
    private void Access(string name, uint fundamental, bool write, Action<IntPtr> visit)
    {
        GtkThread.Check();
        ulong* storage = stackalloc ulong[3] { 0, 0, 0 };
        var value = Abi.g_value_init((IntPtr)storage, (UIntPtr)(fundamental << 2));
        try
        {
            fixed (byte* key = Utf8.Terminated(name))
            {
                if (!write) Abi.g_object_get_property(settings, (IntPtr)key, value);
                visit(value);
                if (write) Abi.g_object_set_property(settings, (IntPtr)key, value);
            }
        }
        finally { Abi.g_value_unset(value); }
    }

    private string? GetString(string key)
    {
        string? result = null;
        Access(key, 16, false, p => result = Utf8.Read(Abi.g_value_get_string(p)));
        return result;
    }

    private int GetInt(string key)
    {
        int result = 0;
        Access(key, 6, false, p => result = Abi.g_value_get_int(p)); // G_TYPE_INT
        return result;
    }

    internal int DoubleClickTime => GetInt("gtk-double-click-time");
    internal int DragDistance => GetInt("gtk-dnd-drag-threshold");
    internal int DoubleClickDistance => GetInt("gtk-double-click-distance");
    internal string? TitlebarDoubleClick => GetString("gtk-titlebar-double-click");
    internal string? FontName => GetString("gtk-font-name");

    internal string ThemeName
    {
        get => GetString(Theme) ?? string.Empty;
        set => Access(Theme, 16, true, p =>
        {
            fixed (byte* text = Utf8.Terminated(value)) Abi.g_value_set_string(p, (IntPtr)text);
        });
    }

    internal bool PreferDark
    {
        get
        {
            bool dark = false;
            Access(Dark, 5, false, p => dark = Abi.g_value_get_boolean(p) != 0);
            return dark;
        }
        set => Access(Dark, 5, true, p => Abi.g_value_set_boolean(p, value ? 1 : 0));
    }

    public void Dispose()
    {
        GtkThread.Check();
        if (themeId != UIntPtr.Zero) Abi.g_signal_handler_disconnect(settings, themeId);
        if (darkId != UIntPtr.Zero) Abi.g_signal_handler_disconnect(settings, darkId);
        themeId = darkId = UIntPtr.Zero;
    }
}
