using System;

namespace MicroSugar.Mxui.GTK.Native.GLib;

/// <summary>A reusable GLib loop on the default context. Quit and let Run return before disposal.</summary>
public sealed class MainLoop : IDisposable
{
    private readonly object gate = new();
    private IntPtr handle = Abi.g_main_loop_new(IntPtr.Zero, 0);

    private IntPtr Handle => handle != IntPtr.Zero ? handle : throw new ObjectDisposedException(nameof(MainLoop));

    public bool IsRunning
    {
        get { lock (gate) return Abi.g_main_loop_is_running(Handle) != 0; }
    }

    public void Run()
    {
        // Keep the loop alive without holding the lock while callbacks or other threads call Quit.
        IntPtr loop;
        lock (gate) loop = Abi.g_main_loop_ref(Handle);
        try { Abi.g_main_loop_run(loop); }
        finally { Abi.g_main_loop_unref(loop); }
    }

    public void Quit()
    {
        lock (gate) Abi.g_main_loop_quit(Handle);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (handle == IntPtr.Zero) return;
            Abi.g_main_loop_unref(handle);
            handle = IntPtr.Zero;
        }
    }
}
