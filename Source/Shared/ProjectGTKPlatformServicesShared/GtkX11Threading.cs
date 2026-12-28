using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformState;
internal static class GtkX11Threading
{
    private static readonly object Gate = new();
    private static bool _attempted;
    // XInitThreads must precede GTK3's first XOpenDisplay. GTK4 also initializes
    // it, but using the same early hook makes both lifecycle entry points safe.
    // Do not load X11 on Windows or require it for a Wayland-only installation.
    internal static void InitializeBeforeToolkit()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            return;
        lock (Gate)
        {
            if (_attempted)
                return;
            var initialized = false;
            try
            {
                initialized = XInitThreads() != 0;
            }
            catch (DllNotFoundException)
            { /* Wayland-only install. */
            }
            catch (EntryPointNotFoundException)
            { /* No X11 transport. */
            }

            // This is a process interop capability shared by independently
            // compiled GL/Skia backends, not a mode or environment preference.
            // A failure disables GLX workers; it must not block software GTK.
            AppContext.SetSwitch("MicroSugar.Mxui.X11.ThreadInitializationFailed", !initialized);
            _attempted = true;
        }
    }

    [DllImport("libX11.so.6", CallingConvention = CallingConvention.Cdecl)]
    private static extern int XInitThreads();
}
