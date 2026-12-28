using System.Runtime.InteropServices;
using Native = MicroSugar.Mxui.GTK.Native.Gdk;
namespace Gdk;

internal static class ScrollDirection
{
    internal const Native.ScrollDirection Up = Native.ScrollDirection.Up, Down = Native.ScrollDirection.Down,
        Left = Native.ScrollDirection.Left, Right = Native.ScrollDirection.Right, Smooth = Native.ScrollDirection.Smooth;
}

internal static class WindowState
{
    internal const Native.WindowState Maximized = Native.WindowState.Maximized, Fullscreen = Native.WindowState.Fullscreen,
        Iconified = Native.WindowState.Iconified, Focused = Native.WindowState.Focused;
}

internal sealed class Pixbuf(nint handle) : IDisposable
{
    internal int Width => A3.gdk_pixbuf_get_width(handle);
    internal int Height => A3.gdk_pixbuf_get_height(handle);
    internal int Rowstride => A3.gdk_pixbuf_get_rowstride(handle);
    internal void Save(string path,string format) { if (gdk_pixbuf_savev(handle,path,format,0,0,0) == 0) throw new IOException(path); }
    internal int NChannels => A3.gdk_pixbuf_get_n_channels(handle);
    internal nint Pixels => A3.gdk_pixbuf_get_pixels(handle);
    public void Dispose() => A3.g_object_unref(handle);
}

internal sealed class Device(nint handle) { internal nint Handle => handle; }
internal sealed class Seat(nint handle)
{
    internal Device Pointer => new(gdk_seat_get_pointer(handle));
    internal Device Keyboard => new(gdk_seat_get_keyboard(handle));
}
internal sealed unsafe class Monitor(nint handle)
{
    internal nint Handle => handle;
    internal (int X,int Y,int Width,int Height) Geometry
    {
        get
        {
            int* v = stackalloc int[4];
            A3.gdk_monitor_get_geometry(handle,(nint)v);
            return (v[0],v[1],v[2],v[3]);
        }
    }
}
internal sealed class Display(nint handle)
{
    internal static Display Default => new(A3.gdk_display_get_default());
    internal nint Handle => handle;
    internal Seat DefaultSeat => new(gdk_display_get_default_seat(handle));
    internal int NMonitors => A3.gdk_display_get_n_monitors(handle);
    internal Monitor GetMonitor(int i) => new(A3.gdk_display_get_monitor(handle,i));
    internal string? Name => Marshal.PtrToStringUTF8(gdk_display_get_name(handle));
}
internal sealed unsafe class Window(nint handle)
{
    internal nint Handle => handle;
    internal Native.WindowState State => (Native.WindowState)A3.gdk_window_get_state(handle);
    internal bool IsVisible => A3.gdk_window_is_visible(handle) != 0;
    internal bool IsViewable => gdk_window_is_viewable(handle) != 0;
    internal int Width => A3.gdk_window_get_width(handle);
    internal int Height => A3.gdk_window_get_height(handle);
    internal bool HasNative => A3.gdk_window_has_native(handle) != 0;
    internal nint? Cursor => gdk_window_get_cursor(handle) is var c && c != 0 ? c : null;
    internal nint UserData { get { nint p = 0; gdk_window_get_user_data(handle,(nint)(&p)); return p; } }
    internal Window[] Children
    {
        get
        {
            var list = gdk_window_get_children(handle);
            var items = new List<Window>();
            try { for (var p = list; p != 0; p = Marshal.ReadIntPtr(p,IntPtr.Size)) items.Add(new(Marshal.ReadIntPtr(p))); }
            finally { A3.g_list_free(list); }
            return items.ToArray();
        }
    }
}

internal enum EventType { ButtonPress = 4, ButtonRelease = 7, KeyPress = 8, KeyRelease = 9, Scroll = 31 }
internal enum Key { End = 0xff57, Return = 0xff0d, Tab = 0xff09, Right = 0xff53, e = 0x65, dead_acute = 0xfe51 }

// GTK3 GdkEventButton, GdkEventScroll and GdkEventKey share the prefix through time.
[StructLayout(LayoutKind.Sequential)]
internal struct Header { internal EventType Type; internal nint Window; internal sbyte Synthetic; internal uint Time; }

internal unsafe class Event(nint handle)
{
    internal nint Handle => handle;
    internal EventType Type { set => ((Header*)handle)->Type = value; }
    internal Window? Window { set => ((Header*)handle)->Window = value?.Handle ?? 0; }
}
internal unsafe class EventButton(nint handle) : Event(handle)
{
    [StructLayout(LayoutKind.Sequential)]
    struct ButtonEvent { internal Header Header; internal double X,Y; internal nint Axes; internal uint State,Button; }
    internal double X { set => ((ButtonEvent*)Handle)->X = value; }
    internal double Y { set => ((ButtonEvent*)Handle)->Y = value; }
    internal uint Button { set => ((ButtonEvent*)Handle)->Button = value; }
}
internal unsafe class EventScroll(nint handle) : Event(handle)
{
    [StructLayout(LayoutKind.Sequential)]
    struct ScrollEvent { internal Header Header; internal double X,Y; internal uint State; internal Native.ScrollDirection Direction; }
    internal double X { set => ((ScrollEvent*)Handle)->X = value; }
    internal double Y { set => ((ScrollEvent*)Handle)->Y = value; }
    internal Native.ScrollDirection Direction { set => ((ScrollEvent*)Handle)->Direction = value; }
}
internal unsafe class EventKey(nint handle) : Event(handle)
{
    [StructLayout(LayoutKind.Sequential)]
    struct KeyEvent { internal Header Header; internal uint State,Value; }
    internal uint KeyValue { set => ((KeyEvent*)Handle)->Value = value; }
}
internal static class EventHelper
{
    internal static Event New(EventType type) => type switch
    {
        EventType.ButtonPress => new EventButton(gdk_event_new((int)type)),
        EventType.KeyPress => new EventKey(gdk_event_new((int)type)),
        EventType.Scroll => new EventScroll(gdk_event_new((int)type)),
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };
    internal static EventKey Copy(EventKey key) => new(gdk_event_copy(key.Handle));
    internal static EventButton Copy(EventButton button) => new(gdk_event_copy(button.Handle));
    internal static void Free(Event input) => gdk_event_free(input.Handle);
    internal static void SetDevice(Event input, Device device) => gdk_event_set_device(input.Handle, device.Handle);
}
