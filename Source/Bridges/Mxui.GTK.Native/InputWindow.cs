using System;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gdk;

// A child GdkWindow with GDK_INPUT_ONLY has no paint target. The reference
// returned by gdk_window_new is consumed by gdk_window_destroy.
internal sealed unsafe class InputWindow : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Attributes
    {
        internal IntPtr Title;
        internal int EventMask, X, Y, Width, Height, Class;
        internal IntPtr Visual;
        internal int WindowType;
        internal IntPtr Cursor, WmName, WmClass;
        internal int OverrideRedirect, TypeHint;
    }

    private readonly IntPtr widget;
    internal IntPtr Handle { get; private set; }

    internal InputWindow(IntPtr widget, int events)
    {
        GtkThread.Check();
        this.widget = widget;
        var bounds = Gtk.Allocation.Bounds(widget);
        Attributes attr = new()
        {
            Class = 1, WindowType = 2, // GDK_INPUT_ONLY, GDK_WINDOW_CHILD
            X = bounds.X, Y = bounds.Y,
            Width = Math.Max(1, bounds.Width), Height = Math.Max(1, bounds.Height),
            EventMask = Abi.gtk_widget_get_events(widget) | events
        };
        Handle = Abi.gdk_window_new(Abi.gtk_widget_get_window(widget), (IntPtr)(&attr), 4 | 8); // GDK_WA_X | GDK_WA_Y
        if (Handle == IntPtr.Zero) throw new InvalidOperationException("GDK input window creation failed.");
        try { Abi.gtk_widget_register_window(widget, Handle); }
        catch { Abi.gdk_window_destroy(Handle); throw; }
    }

    internal void Show() => Abi.gdk_window_show(Handle);
    internal void Hide() => Abi.gdk_window_hide(Handle);
    internal void MoveResize(int x, int y, int width, int height) => Abi.gdk_window_move_resize(Handle, x, y, width, height);

    public void Dispose()
    {
        GtkThread.Check();
        var window = Handle;
        if (window == IntPtr.Zero) return;
        Handle = IntPtr.Zero;
        try { Abi.gtk_widget_unregister_window(widget, window); }
        finally { Abi.gdk_window_destroy(window); }
    }
}
