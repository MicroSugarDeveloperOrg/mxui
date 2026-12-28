using System;
using System.Threading;

namespace MicroSugar.Mxui.GTK.Native;

public enum NativeOwnership { Borrowed, Transfer }

internal static class GtkThread
{
    private static Thread? owner;

    // Called by platform initialization on the GTK main loop, never by FromHandle.
    internal static void Initialize()
    {
        lock (typeof(GtkThread))
        {
            if (owner != null) { Check(); return; }
            if (Abi.gtk_init_check(IntPtr.Zero, IntPtr.Zero) == 0)
                throw new InvalidOperationException("GTK could not connect to the display.");
            owner = Thread.CurrentThread;
        }
    }

    internal static void Check()
    {
        if (Thread.CurrentThread != owner)
            throw new InvalidOperationException("Use the initialized GTK UI thread.");
    }
}

internal static class WebKitAbi
{
    // Probe the engine once. All WebKit and JavaScriptCore calls use the same ABI.
    private static readonly Lazy<bool> Version = new(() =>
    {
        if (Available("libwebkit2gtk-4.1.so.0")) return true;
        if (Available("libwebkit2gtk-4.0.so.37")) return false;
        throw new DllNotFoundException("WebKit2GTK 4.1 or 4.0 is required.");
    });

    internal static bool Use41 => Version.Value;

    private static unsafe bool Available(string name)
    {
        fixed (byte* path = Utf8.Terminated(name))
        {
            var module = Abi.g_module_open((IntPtr)path, 0);
            if (module == IntPtr.Zero) return false;
            // Pin until process exit: GType registrations outlive individual views.
            return true;
        }
    }
}
