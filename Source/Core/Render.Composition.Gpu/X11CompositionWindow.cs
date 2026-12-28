using System.Runtime.InteropServices;
using System.Threading;

namespace MicroSugar.Mxui.Rendering.IndependentGpu;

/// <summary>A worker-owned X11 connection and input-transparent opaque child. Never accesses
/// GDK's Xlib connection or changes its process-wide error handler. Checked XCB requests
/// turn destroyed-parent/protocol errors into recoverable feature errors.</summary>
public sealed unsafe class X11CompositionWindow : IEglCompositionWindow, IEglVisualFilter
{
    private readonly uint _parent;
    private readonly string _displayName;
    private Geometry _geometry;
    private Geometry? _applied;
    private nint _display, _connection;
    private uint _window, _colormap;
    public bool IsAndroid => false;
    public sealed record Geometry(int X, int Y, int Width, int Height, int ClipX, int ClipY, int ClipWidth, int ClipHeight);
    public X11CompositionWindow(nuint parent, string displayName, Geometry geometry)
    {
        if (parent == 0 || parent > uint.MaxValue) throw new ArgumentOutOfRangeException(nameof(parent));
        _parent = (uint)parent; _displayName = displayName ?? throw new ArgumentNullException(nameof(displayName)); _geometry = geometry;
    }
    /// <summary>UI publishes immutable geometry; native requests run only on the GPU worker.</summary>
    public bool SetGeometry(Geometry geometry)
    { if (Equals(Volatile.Read(ref _geometry), geometry)) return false; Volatile.Write(ref _geometry, geometry); return true; }
    public nint OpenDisplay()
    {
        _display = XOpenDisplay(_displayName); if (_display == 0) throw new NotSupportedException("Cannot open an independent X11 display connection.");
        _connection = XGetXCBConnection(_display); if (_connection == 0) throw new NotSupportedException("X11/XCB interop unavailable.");
        var reply = AttributesReply(_connection, Attributes(_connection, _parent), out var error);
        try
        {
            if (reply == 0 || error != 0) throw new NotSupportedException("X11 parent disappeared.");
            _visual = Marshal.ReadInt32(reply, 8);
        }
        finally { if (reply != 0) Free(reply); if (error != 0) Free(error); }
        return _display;
    }
    private int _visual;
    private bool _mapped;
    string IEglVisualFilter.VisualRequirement => "EGL must support the X11 parent visual.";
    bool IEglVisualFilter.AcceptsVisual(int nativeVisualId) => nativeVisualId != 0 && nativeVisualId == _visual;
    internal bool IsMapped => _mapped;
    internal void MapForSwap()
    {
        if (_mapped) return;
        Check(Map(_connection, _window));
        _mapped = true;
    }
    internal void Withdraw()
    {
        if (!_mapped) return;
        Check(Unmap(_connection, _window));
        _mapped = false;
    }
    public nint CreateWindow(int nativeVisualId, RenderSurfaceInfo info)
    {
        IEglVisualFilter filter = this;
        if (!filter.AcceptsVisual(nativeVisualId)) throw new NotSupportedException(filter.VisualRequirement);
        _colormap = GenerateId(_connection); Check(CreateColormap(_connection, 0, _colormap, _parent, (uint)nativeVisualId));
        _window = GenerateId(_connection); uint* values = stackalloc uint[] { 0, 0, 1, _colormap };
        Check(Create(_connection, 0, _window, _parent, 0, 0, 1, 1, 0, 1, (uint)nativeVisualId, 0x2209, values));
        // ShapeInput=2, ShapeSet=0. Empty input region passes pointer events to GTK.
        Check(ShapeRectangles(_connection, 0, 2, 0, _window, 0, 0, 0, null));
        Resize(info); Flush(_connection); return (nint)_window;
    }
    public void Resize(RenderSurfaceInfo info)
    {
        var g = Volatile.Read(ref _geometry); if (Equals(g, _applied)) return;
        uint* values = stackalloc uint[] { unchecked((uint)g.X), unchecked((uint)g.Y), (uint)Math.Max(1, g.Width), (uint)Math.Max(1, g.Height), 0 };
        Check(Configure(_connection, _window, 1 | 2 | 4 | 8 | 64, values)); // stack mode Above
        var rect = new ShapeRect { X = checked((short)g.ClipX), Y = checked((short)g.ClipY), Width = checked((ushort)Math.Max(0, g.ClipWidth)), Height = checked((ushort)Math.Max(0, g.ClipHeight)) };
        Check(ShapeRectangles(_connection, 0, 0, 0, _window, 0, 0, rect.Width == 0 || rect.Height == 0 ? 0u : 1u, &rect));
        Flush(_connection); _applied = g;
    }
    [DllImport("libxcb.so.1", EntryPoint = "xcb_get_window_attributes")] private static extern uint Attributes(nint connection, uint window);
    [DllImport("libxcb.so.1", EntryPoint = "xcb_get_window_attributes_reply")] private static extern nint AttributesReply(nint connection, uint cookie, out nint error);
    [DllImport("libxcb.so.1", EntryPoint = "xcb_unmap_window_checked")] private static extern uint Unmap(nint connection, uint window);
    private void Check(uint cookie)
    {
        var error = RequestCheck(_connection, cookie); if (error == 0) return;
        var code = Marshal.ReadByte(error, 1); Free(error); throw new InvalidOperationException("Independent X11 request failed, protocol error " + code + ".");
    }
    public void Dispose()
    {
        if (_display == 0) return;
        // Parent may already be destroyed. Consume BadWindow rather than forwarding it
        // through Xlib's fatal default handler or GDK's unrelated error traps.
        if (_window != 0) { var error = RequestCheck(_connection, Destroy(_connection, _window)); if (error != 0) Free(error); _window = 0; }
        if (_colormap != 0) { var error = RequestCheck(_connection, FreeColormap(_connection, _colormap)); if (error != 0) Free(error); _colormap = 0; }
        XCloseDisplay(_display); _display = _connection = 0;
    }
    [StructLayout(LayoutKind.Sequential)] private struct ShapeRect { public short X, Y; public ushort Width, Height; }
    [DllImport("libX11.so.6")] private static extern nint XOpenDisplay(string name);
    [DllImport("libX11.so.6")] private static extern int XCloseDisplay(nint display);
    [DllImport("libX11-xcb.so.1")] private static extern nint XGetXCBConnection(nint display);
    [DllImport("libc.so.6", EntryPoint = "free")] private static extern void Free(nint pointer);
    [DllImport("libxcb.so.1", EntryPoint = "xcb_generate_id")] private static extern uint GenerateId(nint connection);
    [DllImport("libxcb.so.1", EntryPoint = "xcb_create_colormap_checked")] private static extern uint CreateColormap(nint connection, byte allocate, uint id, uint window, uint visual);
    [DllImport("libxcb.so.1", EntryPoint = "xcb_create_window_checked")] private static extern uint Create(nint connection, byte depth, uint id, uint parent, short x, short y, ushort width, ushort height, ushort border, ushort windowClass, uint visual, uint mask, uint* values);
    [DllImport("libxcb.so.1", EntryPoint = "xcb_configure_window_checked")] private static extern uint Configure(nint connection, uint window, ushort mask, uint* values);
    [DllImport("libxcb.so.1", EntryPoint = "xcb_map_window_checked")] private static extern uint Map(nint connection, uint window);
    [DllImport("libxcb.so.1", EntryPoint = "xcb_destroy_window_checked")] private static extern uint Destroy(nint connection, uint window);
    [DllImport("libxcb.so.1", EntryPoint = "xcb_free_colormap_checked")] private static extern uint FreeColormap(nint connection, uint id);
    [DllImport("libxcb.so.1", EntryPoint = "xcb_request_check")] private static extern nint RequestCheck(nint connection, uint cookie);
    [DllImport("libxcb.so.1", EntryPoint = "xcb_flush")] private static extern int Flush(nint connection);
    [DllImport("libxcb-shape.so.0", EntryPoint = "xcb_shape_rectangles_checked")] private static extern uint ShapeRectangles(nint connection, byte operation, byte kind, byte ordering, uint window, short x, short y, uint count, ShapeRect* rectangles);
}
