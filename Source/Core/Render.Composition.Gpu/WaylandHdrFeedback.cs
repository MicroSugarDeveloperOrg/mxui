using System.Runtime.InteropServices;
using A = MicroSugar.Mxui.Rendering.IndependentGpu.WaylandNativeApi.Argument;

namespace MicroSugar.Mxui.Rendering.IndependentGpu;

// Queries the mapped GTK parent only. EGL owns the child's source colorspace;
// creating a second color-management-surface on it could disconnect the whole app.
internal sealed unsafe class WaylandHdrFeedback : IDisposable
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Empty(nint data, nint proxy);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void UInt(nint data, nint proxy, uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Pair(nint data, nint proxy, uint a, uint b);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Triple(nint data, nint proxy, uint a, uint b, uint c);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Primaries(nint data, nint proxy, int a, int b, int c, int d, int e, int f, int g, int h);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Failed(nint data, nint proxy, uint cause, nint message);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Global(nint data, nint registry, uint name, nint type, uint version);
    private static readonly UInt Ignore = (_, _, _) => { }, Feature = (d, _, f) => S(d)._parametric |= f == 1;
    private static readonly Empty ManagerDone = (d, _) => S(d)._managerDone = true;
    private static readonly UInt Changed = (d, _, _) => S(d)._changed = true;
    private static readonly Global Added = (d, registry, name, type, _) => S(d).Safe(() => S(d).Bind(registry, name, type));
    private static readonly UInt Removed = (_, _, _) => { };
    private static readonly Failed DescriptionFailed = (d, _, cause, message) => S(d)._error = new NotSupportedException("Wayland preferred HDR description failed (" + cause + "): " + Marshal.PtrToStringAnsi(message));
    private static readonly UInt Ready = (d, _, _) => S(d).Safe(() => S(d).ReadInformation());
    private static readonly Empty Done = (d, proxy) => S(d).Safe(() => { var s = S(d); s._api.DestroyProxy(proxy); s._information = 0; s._state.Complete = true; });
    private static readonly Pair Icc = (d, _, fd, _) => { Close(unchecked((int)fd)); S(d)._error = new NotSupportedException("HDR requires a parametric output description."); };
    private static readonly Primaries IgnorePrimaries = (_, _, _, _, _, _, _, _, _, _) => { };
    private static readonly Triple Luminances = (d, _, _, max, white) => { S(d)._state.PrimaryMaximum = max; S(d)._state.ReferenceWhite = white; };
    private static readonly Pair Target = (d, _, _, max) => S(d)._state.TargetMaximum = max;
    private readonly WaylandNativeApi _api;
    private readonly nint _display, _queue;
    private readonly WaylandHdrOutputState _state = new();
    private GCHandle _handle;
    private readonly List<nint> _tables = new();
    private nint _registry, _manager, _feedback, _description, _information;
    private bool _managerDone, _parametric, _changed, _disposed;
    private Exception? _error;
    private static WaylandHdrFeedback S(nint d) => (WaylandHdrFeedback)GCHandle.FromIntPtr(d).Target!;
    internal WaylandHdrFeedback(WaylandNativeApi api, nint display, nint queue) { _api = api; _display = display; _queue = queue; _handle = GCHandle.Alloc(this); }
    private void Safe(Action action) { try { action(); } catch (Exception error) { _error = error; } }
    private void Listen(nint proxy, params nint[] callbacks)
    {
        if (proxy == 0) throw new NotSupportedException("Wayland HDR proxy allocation failed.");
        var table = Marshal.AllocHGlobal(callbacks.Length * sizeof(nint)); _tables.Add(table);
        for (var i = 0; i < callbacks.Length; i++) ((nint*)table)[i] = callbacks[i];
        if (_api.AddListener(proxy, (nint*)table, GCHandle.ToIntPtr(_handle)) != 0) throw new InvalidOperationException("Could not listen to Wayland HDR metadata.");
    }
    private void Bind(nint registry, uint name, nint type)
    {
        if (_manager != 0 || Marshal.PtrToStringAnsi(type) != "wp_color_manager_v1") return;
        _manager = _api.Bind(registry, name, _api.Colors.Manager, 1);
        Listen(_manager, Marshal.GetFunctionPointerForDelegate(Ignore), Marshal.GetFunctionPointerForDelegate(Feature), Marshal.GetFunctionPointerForDelegate(Ignore), Marshal.GetFunctionPointerForDelegate(Ignore), Marshal.GetFunctionPointerForDelegate(ManagerDone));
    }
    internal void DiscoverManager()
    {
        var wrapper = _api.Wrapper(_display); if (wrapper == 0) throw new NotSupportedException("No HDR registry wrapper.");
        try { _api.SetQueue(wrapper, _queue); A* a = stackalloc A[1]; a[0].Pointer = 0; _registry = _api.New(wrapper, 1, _api.RegistryInterface, 1, a); }
        finally { _api.DestroyWrapper(wrapper); }
        Listen(_registry, Marshal.GetFunctionPointerForDelegate(Added), Marshal.GetFunctionPointerForDelegate(Removed)); Roundtrip(); Roundtrip();
        if (_manager == 0 || !_managerDone || !_parametric) throw new NotSupportedException("Wayland HDR requires color-management-v1 with parametric preferred descriptions.");
    }
    internal void ObserveParent(nint mappedParent)
    {
        A* args = stackalloc A[2]; args[0].Pointer = 0; args[1].Pointer = mappedParent;
        _feedback = _api.New(_manager, 3, _api.Colors.Feedback, 1, args); Listen(_feedback, Marshal.GetFunctionPointerForDelegate(Changed));
        // Initial preferred_changed and ready/info replies may be interleaved. Stay on
        // this private worker queue, never wait for these roundtrips on GTK's UI thread.
        RequestPreferred();
    }
    internal void CompleteInitialization()
    {
        for (var i = 0; i < 8; i++) { Roundtrip(); if (_information == 0 && _changed) RequestPreferred(); if (_state.Complete && !_changed) break; }
        Validate();
    }
    private void Roundtrip() { if (_api.Roundtrip(_display, _queue) < 0) throw new NotSupportedException("Wayland HDR metadata discovery failed."); if (_error is not null) throw new NotSupportedException("Wayland HDR negotiation failed.", _error); }
    private void RequestPreferred()
    {
        _api.Destroy(_description); _description = 0; _changed = false; _state.Changed();
        A* a = stackalloc A[1]; a[0].Pointer = 0; _description = _api.New(_feedback, 2, _api.Colors.Description, 1, a); Listen(_description, Marshal.GetFunctionPointerForDelegate(DescriptionFailed), Marshal.GetFunctionPointerForDelegate(Ready));
    }
    private void ReadInformation()
    {
        A* a = stackalloc A[1]; a[0].Pointer = 0; _information = _api.New(_description, 1, _api.Colors.Information, 1, a);
        Listen(_information, Marshal.GetFunctionPointerForDelegate(Done), Marshal.GetFunctionPointerForDelegate(Icc), Marshal.GetFunctionPointerForDelegate(IgnorePrimaries), Marshal.GetFunctionPointerForDelegate(Ignore), Marshal.GetFunctionPointerForDelegate(Ignore), Marshal.GetFunctionPointerForDelegate(Ignore), Marshal.GetFunctionPointerForDelegate(Luminances), Marshal.GetFunctionPointerForDelegate(IgnorePrimaries), Marshal.GetFunctionPointerForDelegate(Target), Marshal.GetFunctionPointerForDelegate(Ignore), Marshal.GetFunctionPointerForDelegate(Ignore));
    }
    internal void Validate()
    {
        if (_error is not null) throw new NotSupportedException("Wayland HDR feedback failed.", _error);
        if (_changed) throw new NotSupportedException("The Wayland output color volume changed. Retry presentation to renegotiate HDR.");
        _state.Validate();
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        if (_api.DisplayError(_display) == 0) { if (_information != 0) _api.DestroyProxy(_information); _api.Destroy(_description); _api.Destroy(_feedback); _api.Destroy(_manager); if (_registry != 0) _api.DestroyProxy(_registry); }
        foreach (var p in _tables) Marshal.FreeHGlobal(p); _tables.Clear(); if (_handle.IsAllocated) _handle.Free();
    }
    [DllImport("libc.so.6", EntryPoint = "close")] private static extern int Close(int fd);
}
