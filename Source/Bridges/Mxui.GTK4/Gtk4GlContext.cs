using Gtk;

namespace MicroSugar.Mxui.GTK4;

/// <summary>Chooses a GL API compatible with the shared root context of this display.</summary>
/// <remarks>Use on the GTK thread. Probing happens once per display.</remarks>
public static class Gtk4GlContext
{
    private static nint _display;
    private static bool _openGles;
    private static string? _failure;

    /// <summary>测试用：要求一个不存在的版本，让上下文创建失败。</summary>
    internal static (int Major, int Minor)? RequiredVersionForTests;

    /// <summary>Configure before realization. Read the selected API from the realized area.</summary>
    public static void Configure(GLArea area)
    {
        var openGles = Select(area.GetDisplay());
        area.SetUseEs(openGles);
        var version = RequiredVersionForTests ?? (3, openGles ? 0 : 3);
        area.SetRequiredVersion(version.Item1, version.Item2);
    }

    /// <summary>Returns a context error after realization, even if no render signal follows.</summary>
    public static NotSupportedException? GetError(GLArea area)
        => area.GetRealized() && area.GetError() is { } error
            ? new NotSupportedException("GTK4 could not create an OpenGL context: " + error.Message +
                (_failure is null ? "" : " (" + _failure + ")"))
            : null;

    private static bool Select(Gdk.Display display)
    {
        // The other GDK backends create compatible contexts. Keep their desktop GL selection.
        if (!OperatingSystem.IsLinux()) return false;
        var handle = display.Handle.DangerousGetHandle();
        if (handle == _display) return _openGles;
        _display = handle; _openGles = false; _failure = null;
        if (Probe(display, false) is { } desktop)
        {
            if (Probe(display, true) is { } embedded) _failure = "OpenGL 3.3: " + desktop + "; OpenGL ES 3.0: " + embedded;
            else _openGles = true;
        }
        return _openGles;
    }

    private static string? Probe(Gdk.Display display, bool openGles)
    {
        try
        {
            using var context = display.CreateGlContext();
            context.SetUseEs(openGles ? 1 : 0);
            context.SetRequiredVersion(3, openGles ? 0 : 3);
            context.Realize();
            return null;
        }
        catch (GLib.GException error) { return error.Message; }
        // gdk_display_create_gl_context needs GTK 4.6. Older versions keep requesting desktop GL.
        catch (EntryPointNotFoundException) { return openGles ? "unavailable" : null; }
    }
}
