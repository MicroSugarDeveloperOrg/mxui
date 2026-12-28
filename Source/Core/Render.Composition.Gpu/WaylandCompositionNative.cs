using System.Runtime.InteropServices;
using A = MicroSugar.Mxui.Rendering.IndependentGpu.WaylandNativeApi.Argument;

namespace MicroSugar.Mxui.Rendering.IndependentGpu;

internal sealed unsafe class WaylandCompositionNative : IWaylandCompositionNative
{
    private static readonly object CacheGate = new();
    private static readonly Dictionary<nint, Globals> Connections = new();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void GlobalAdded(nint data, nint registry, uint name, nint type, uint version);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void GlobalRemoved(nint data, nint registry, uint name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SurfaceOutput(nint data, nint surface, nint output);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void DisplayClosed(nint display, int error, nint data);
    private static readonly GlobalAdded Added = OnGlobal;
    private static readonly GlobalRemoved Removed = (_, _, _) => { };
    private static readonly SurfaceOutput Output = (_, _, _) => { };
    private static readonly DisplayClosed Closed = OnClosed;
    private readonly WaylandNativeApi _api;
    private readonly nint _gdkDisplay;
    private readonly Action<Action> _post;
    private Globals? _globals;
    private nint _queue, _surface, _subsurface, _viewport, _window;
    private int _pixelWidth, _pixelHeight;
    private WaylandCompositionWindow.Geometry _geometry;
    private bool _disposed;
    private readonly bool _requireHdr;
    private nint _hdrQueue;
    private WaylandHdrFeedback? _hdr;
    public nint Display { get; }
    internal WaylandCompositionNative(nint gdkDisplay, nint display, Action<Action> post, bool requireHdr = false)
    {
        if (gdkDisplay == 0 || display == 0) throw new ArgumentException("A live GDK Wayland display is required.");
        _requireHdr = requireHdr; _api = WaylandNativeApi.Shared.Value; Display = display; _post = post; _gdkDisplay = GObjectRef(gdkDisplay);
        try
        {
            // Register closed on GTK before starting a worker; a late worker must not subscribe
            // after the close notification and then use a stale borrowed wl_display pointer.
            lock (CacheGate)
            {
                if (!Connections.TryGetValue(Display, out _globals))
                {
                    if (Connections.Count >= 16) throw new NotSupportedException("Wayland composition supports at most 16 live display connections.");
                    _globals = new(_api, Display); Connections.Add(Display, _globals);
                    SignalConnect(_gdkDisplay, "closed", Marshal.GetFunctionPointerForDelegate(Closed), Display, 0, 0);
                }
            }
        }
        catch { GObjectUnref(_gdkDisplay); throw; }
    }
    public void DiscoverGlobals()
    {
        if (_globals!.Closed) throw new NotSupportedException("GTK's Wayland display was closed before initialization.");
        _globals.Initialize();
        if (_globals.Compositor == 0 || _globals.Subcompositor == 0) throw new NotSupportedException("Wayland compositor/subcompositor globals are required.");
        if (_requireHdr)
        {
            _hdrQueue = _api.CreateQueue(Display); if (_hdrQueue == 0) throw new NotSupportedException("No HDR discovery queue.");
            _hdr = new(_api, Display, _hdrQueue); _hdr.DiscoverManager();
        }
    }
    private static void OnClosed(nint gdkDisplay, int error, nint display)
    { lock (CacheGate) { if (Connections.TryGetValue(display, out var globals)) { globals.Closed = true; Connections.Remove(display); } } }
    private void CheckConnection()
    { if (_globals is null || _globals.Closed || _api.DisplayError(Display) != 0) throw new InvalidOperationException("GTK's Wayland connection is closed or faulted."); }
    public void CreateSubsurface(nint parent, WaylandCompositionWindow.Geometry geometry, RenderSurfaceInfo info)
    {
        CheckConnection(); _queue = _api.CreateQueue(Display); if (_queue == 0) throw new InvalidOperationException("No Wayland event queue.");
        var wrapper = _api.Wrapper(_globals!.Compositor);
        if (wrapper == 0) throw new InvalidOperationException("No Wayland compositor wrapper.");
        try
        {
            _api.SetQueue(wrapper, _queue); A* a = stackalloc A[1]; a[0].Pointer = 0;
            _surface = _api.New(wrapper, 0, _api.SurfaceInterface, Math.Min(4u, _api.Version(wrapper)), a);
        }
        finally { _api.DestroyWrapper(wrapper); }
        if (_surface == 0) throw new InvalidOperationException("No Wayland child surface.");
        var output = Marshal.GetFunctionPointerForDelegate(Output); nint* listeners = stackalloc nint[] { output, output };
        // Listener table must outlive the proxy, unlike the marshalled request argument arrays.
        _surfaceListeners = Marshal.AllocHGlobal(2 * sizeof(nint)); ((nint*)_surfaceListeners)[0] = listeners[0]; ((nint*)_surfaceListeners)[1] = listeners[1];
        if (_api.AddListener(_surface, (nint*)_surfaceListeners, 0) != 0) throw new InvalidOperationException("Could not attach Wayland surface listener.");
        A* args = stackalloc A[3]; args[0].Pointer = 0; args[1].Pointer = _surface; args[2].Pointer = parent;
        _subsurface = _api.New(_globals.Subcompositor, 1, _api.SubsurfaceInterface, 1, args);
        if (_subsurface == 0) throw new InvalidOperationException("No Wayland subsurface role.");
        _api.Request(_subsurface, 5); // set_desync: EGL child commits do not wait for a GTK frame.
        args[0].Pointer = 0; var region = _api.New(_globals.Compositor, 1, _api.RegionInterface, 1, args);
        if (region == 0) throw new InvalidOperationException("No Wayland input region.");
        try { args[0].Pointer = region; _api.Request(_surface, 5, args); } finally { _api.Destroy(region); }
        if (_globals.Viewporter != 0)
        {
            args[0].Pointer = 0; args[1].Pointer = _surface; _viewport = _api.New(_globals.Viewporter, 1, _api.ViewportInterface, 1, args);
            if (_viewport == 0) throw new InvalidOperationException("No Wayland viewport.");
        }
        SetGeometry(geometry, info); _hdr?.ObserveParent(parent);
    }
    private nint _surfaceListeners;
    public void SetGeometry(WaylandCompositionWindow.Geometry geometry, RenderSurfaceInfo info)
    {
        CheckConnection(); _geometry = geometry;
        A* a = stackalloc A[2]; a[0].Integer = geometry.X; a[1].Integer = geometry.Y; _api.Request(_subsurface, 1, a);
        SetBufferMapping(geometry, info);
        if (geometry.ClipWidth == 0 || geometry.ClipHeight == 0) Unmap();
        // Do not wl_surface_commit(parent): its pending state belongs to GTK.
        _api.Flush(Display);
    }
    private void SetBufferMapping(WaylandCompositionWindow.Geometry geometry, RenderSurfaceInfo info)
    {
        A* a = stackalloc A[2];
        if (_viewport != 0)
        { a[0].Integer = geometry.Width; a[1].Integer = geometry.Height; _api.Request(_viewport, 2, a); }
        else
        {
            var sx = (double)info.PixelWidth / geometry.Width; var sy = (double)info.PixelHeight / geometry.Height;
            var scale = (int)Math.Round(sx);
            if (_api.Version(_surface) < 3 || scale < 1 || Math.Abs(sx - scale) > .001 || Math.Abs(sy - scale) > .001)
                throw new NotSupportedException("Fractional Wayland scaling requires the wp_viewporter protocol.");
            a[0].Integer = scale; _api.Request(_surface, 8, a);
        }
    }
    public void PrepareEglWindow() => _hdr?.CompleteInitialization();
    public nint CreateEglWindow(RenderSurfaceInfo info)
    {
        CheckConnection();
        _window = _api.CreateEglWindow(_surface, info.PixelWidth, info.PixelHeight);
        if (_window == 0) throw new InvalidOperationException("No Wayland EGL window.");
        _pixelWidth = info.PixelWidth; _pixelHeight = info.PixelHeight; return _window;
    }
    public void ResizeEglWindow(RenderSurfaceInfo info)
    {
        CheckConnection(); if (_pixelWidth == info.PixelWidth && _pixelHeight == info.PixelHeight) return;
        SetBufferMapping(_geometry, info); // Integer-DPI fallback must track scale changes even if GTK allocation is unchanged.
        _api.ResizeEglWindow(_window, info.PixelWidth, info.PixelHeight, 0, 0); _pixelWidth = info.PixelWidth; _pixelHeight = info.PixelHeight;
    }
    public void DispatchPending() { CheckConnection(); if (_api.DispatchPending(Display, _queue) < 0) throw new InvalidOperationException("Wayland event queue failed."); if (_hdrQueue != 0 && _api.DispatchPending(Display, _hdrQueue) < 0) throw new InvalidOperationException("Wayland HDR event queue failed."); _hdr?.Validate(); }
    public void Unmap()
    {
        CheckConnection(); if (_surface == 0) return;
        A* a = stackalloc A[3]; a[0].Pointer = 0; a[1].Integer = 0; a[2].Integer = 0;
        _api.Request(_surface, 1, a); _api.Request(_surface, 6); _api.Flush(Display);
    }
    public void DetachSubsurface()
    { if (_subsurface == 0) return; if (_globals?.Closed != true) _api.Destroy(_subsurface); _subsurface = 0; }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        try
        {
            if (_window != 0) { _api.DestroyEglWindow(_window); _window = 0; }
            _hdr?.Dispose(); _hdr = null;
            if (_globals?.Closed != true)
            {
                _api.Destroy(_viewport); DetachSubsurface(); _api.Destroy(_surface);
                if (_queue != 0) _api.DestroyQueue(_queue);
                if (_hdrQueue != 0) _api.DestroyQueue(_hdrQueue);
            }
            _surface = _viewport = _queue = _hdrQueue = 0;
            if (_surfaceListeners != 0) { Marshal.FreeHGlobal(_surfaceListeners); _surfaceListeners = 0; }
        }
        finally { _post(() => GObjectUnref(_gdkDisplay)); } // Display finalization, unlike EGL cleanup, belongs to GTK.
    }
    private sealed class Globals
    {
        internal readonly WaylandNativeApi Api; internal readonly nint Display;
        internal nint Compositor, Subcompositor, Viewporter; internal volatile bool Closed;
        private bool _initialized; private Exception? _error;
        internal Globals(WaylandNativeApi api, nint display) { Api = api; Display = display; }
        internal void Initialize()
        {
            lock (this)
            {
                if (_initialized) { if (_error is not null) throw new NotSupportedException("Wayland globals discovery failed.", _error); return; }
                _initialized = true; var queue = Api.CreateQueue(Display); var registry = (nint)0; var wrapper = (nint)0;
                var handle = GCHandle.Alloc(this); nint* listeners = stackalloc nint[] { Marshal.GetFunctionPointerForDelegate(Added), Marshal.GetFunctionPointerForDelegate(Removed) };
                try
                {
                    if (queue == 0 || Closed) throw new NotSupportedException("No Wayland discovery queue.");
                    wrapper = Api.Wrapper(Display); if (wrapper == 0) throw new NotSupportedException("No Wayland discovery wrapper.");
                    Api.SetQueue(wrapper, queue); A* a = stackalloc A[1]; a[0].Pointer = 0;
                    registry = Api.New(wrapper, 1, Api.RegistryInterface, 1, a);
                    if (registry == 0 || Api.AddListener(registry, listeners, GCHandle.ToIntPtr(handle)) != 0 || Api.Roundtrip(Display, queue) < 0)
                        throw new NotSupportedException("Wayland globals discovery failed.");
                    if (_error is not null) throw new NotSupportedException("Wayland globals binding failed.", _error);
                }
                catch (Exception error) { _error = error; throw; }
                finally
                {
                    if (!Closed)
                    {
                        // Also detach partial bindings after a discovery failure, before destroying their queue.
                        // These eventless globals live once per connection, not once per page/host.
                        if (Compositor != 0) Api.SetQueue(Compositor, 0);
                        if (Subcompositor != 0) Api.SetQueue(Subcompositor, 0);
                        if (Viewporter != 0) Api.SetQueue(Viewporter, 0);
                        if (registry != 0) Api.DestroyProxy(registry);
                        if (wrapper != 0) Api.DestroyWrapper(wrapper);
                        if (queue != 0) Api.DestroyQueue(queue);
                    }
                    handle.Free();
                }
            }
        }
        internal void Bind(nint registry, uint name, string type, uint version)
        {
            if (type == "wl_compositor" && Compositor == 0) Compositor = Api.Bind(registry, name, Api.CompositorInterface, Math.Min(version, 4));
            else if (type == "wl_subcompositor" && Subcompositor == 0) Subcompositor = Api.Bind(registry, name, Api.SubcompositorInterface, 1);
            else if (type == "wp_viewporter" && Viewporter == 0) Viewporter = Api.Bind(registry, name, Api.ViewporterInterface, 1);
        }
        internal void RecordError(Exception error) => _error = error;
    }
    private static void OnGlobal(nint data, nint registry, uint name, nint type, uint version)
    {
        var globals = (Globals)GCHandle.FromIntPtr(data).Target!;
        try { globals.Bind(registry, name, Marshal.PtrToStringAnsi(type) ?? string.Empty, version); }
        catch (Exception error) { globals.RecordError(error); } // Exceptions may never unwind into libwayland.
    }
    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_object_ref")] private static extern nint GObjectRef(nint value);
    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_object_unref")] private static extern void GObjectUnref(nint value);
    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_signal_connect_data")] private static extern ulong SignalConnect(nint instance, string signal, nint callback, nint data, nint destroy, int flags);
}