using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformState;

/// <summary>All GTK toplevels (including native dialogs), not the most recently focused window.
/// Activity updates are coalesced at a main-loop boundary; destroyed GTK3
/// windows release their native subscriptions and references immediately. No polling.</summary>
internal sealed unsafe class GtkApplicationStateSource(bool gtk4) : ApplicationStateSourceBase
{
    Native? _native;
    GCHandle _lease;
    long _version;
    uint _idle, _mapSignal;
    nuint _mapHook;
    nint _toplevelModel;
    nuint _modelWatch;
    readonly Dictionary<nint, (nuint Focus, nuint Destroy)> _windows = new();
    public override ApplicationStateCapabilities Capabilities => ApplicationStateCapabilities.Activity;
    protected override void StartCore(long version)
    {
        _version = version;
        _native = new Native(gtk4);
        _lease = GCHandle.Alloc(this);
        _mapSignal = _native.SignalLookup("map", _native.WidgetType());
        _mapHook = _native.AddHook(_mapSignal, GCHandle.ToIntPtr(_lease));
        if (_mapHook == 0) throw new InvalidOperationException("GTK map signal observation is unavailable.");
        if (gtk4)
        {
            // GTK4 removed Gtk.Widget::destroy. Observe the real toplevel model,
            // so closing an inactive window cannot leave our strong reference behind.
            _toplevelModel = _native.ToplevelModel(); _native.Ref(_toplevelModel);
            _modelWatch = _native.Connect(_toplevelModel, "items-changed", Marshal.GetFunctionPointerForDelegate(ModelCallback), GCHandle.ToIntPtr(_lease));
        }
        Refresh();
    }
    void Queue()
    {
        if (!IsCurrent(_version) || _idle != 0 || _native is null) return;
        _idle = _native.Idle(GCHandle.ToIntPtr(_lease));
    }
    void Refresh()
    {
        var native = _native;
        if (native is null || !IsCurrent(_version)) return;
        var current = native.Windows();
        foreach (var window in _windows.Keys.ToArray())
            if (!current.Contains(window)) Detach(window);
        foreach (var window in current)
        {
            if (_windows.ContainsKey(window)) continue;
            native.Ref(window);
            nuint focus = 0, destroy = 0;
            try
            {
                focus = native.Connect(window, "notify::is-active", Marshal.GetFunctionPointerForDelegate(NotifyCallback), GCHandle.ToIntPtr(_lease));
                destroy = gtk4 ? native.Connect(window, "notify::visible", Marshal.GetFunctionPointerForDelegate(NotifyCallback), GCHandle.ToIntPtr(_lease)) :
                    native.Connect(window, "destroy", Marshal.GetFunctionPointerForDelegate(DestroyCallback), GCHandle.ToIntPtr(_lease));
                _windows.Add(window, (focus, destroy));
            }
            catch { if (focus != 0) native.Disconnect(window, focus); if (destroy != 0) native.Disconnect(window, destroy); native.Unref(window); throw; }
        }
        var active = current.Any(window => native.Active(window));
        Publish(_version, new(activity: active ? ApplicationActivity.Active : ApplicationActivity.Inactive));
    }
    void Detach(nint window)
    {
        if (!_windows.TryGetValue(window, out var signals)) return;
        var native = _native!; _windows.Remove(window);
        if (signals.Focus != 0) native.Disconnect(window, signals.Focus);
        if (signals.Destroy != 0) native.Disconnect(window, signals.Destroy);
        native.Unref(window);
    }
    protected override void StopCore()
    {
        var native = _native;
        if (native is null) return;
        if (_idle != 0) { native.RemoveIdle(_idle); _idle = 0; }
        if (_mapHook != 0) { native.RemoveHook(_mapSignal, _mapHook); _mapHook = 0; }
        if (_toplevelModel != 0)
        {
            if (_modelWatch != 0) native.Disconnect(_toplevelModel, _modelWatch);
            _modelWatch = 0; native.Unref(_toplevelModel); _toplevelModel = 0;
        }
        foreach (var window in _windows.Keys.ToArray()) Detach(window);
        // All callbacks run on the GTK thread. Disconnect/remove before freeing callback data.
        if (_lease.IsAllocated) _lease.Free();
        _native = null; native.Dispose();
    }
    static GtkApplicationStateSource Owner(nint data) => (GtkApplicationStateSource)GCHandle.FromIntPtr(data).Target!;
    static void Safe(nint data, bool refresh)
    {
        var owner = Owner(data);
        try { if (refresh) { owner._idle = 0; owner.Refresh(); } else owner.Queue(); }
        catch (Exception error) { try { owner.OnCallbackError(error); } catch { } }
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Notify(nint instance, nint spec, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Destroy(nint instance, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Map(nint hint, uint count, nint values, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Idle(nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Model(nint model, uint position, uint removed, uint added, nint data);
    static readonly Notify NotifyCallback = Notified;
    static readonly Destroy DestroyCallback = Destroyed;
    static readonly Map MapCallback = Mapped;
    static readonly Idle IdleCallback = IdleReady;
    static readonly Model ModelCallback = ModelChanged;
    static void ModelChanged(nint model, uint position, uint removed, uint added, nint data) => Safe(data, false);
    static void Notified(nint instance, nint spec, nint data) => Safe(data, false);
    static void Destroyed(nint instance, nint data)
    {
        var owner = Owner(data);
        try
        {
            if (!owner.IsCurrent(owner._version) || owner._native is null) return;
            // GTK3 destroy asks holders to release their references now. The
            // main loop may exit before the queued refresh; don't retain the
            // window or its signal IDs until shutdown.
            owner.Detach(instance);
            owner.Queue();
        }
        catch (Exception error) { try { owner.OnCallbackError(error); } catch { } }
    }
    static int Mapped(nint hint, uint count, nint values, nint data) { Safe(data, false); return 1; }
    static int IdleReady(nint data) { Safe(data, true); return 0; }

    // Static native exports, not a runtime-generated managed proxy. Library references are owned.
    sealed class Native : IDisposable
    {
        nint _gtk, _object, _glib, _widgetClass;
        readonly delegate* unmanaged[Cdecl]<nint> _windows;
        readonly delegate* unmanaged[Cdecl]<nint> _toplevelModel;
        readonly delegate* unmanaged[Cdecl]<nint, int> _active;
        readonly delegate* unmanaged[Cdecl]<nuint> _widgetType;
        readonly delegate* unmanaged[Cdecl]<nint, nuint, uint> _lookup;
        readonly delegate* unmanaged[Cdecl]<uint, uint, nint, nint, nint, nuint> _addHook;
        readonly delegate* unmanaged[Cdecl]<uint, nuint, void> _removeHook;
        readonly delegate* unmanaged[Cdecl]<nint, nint, nint, nint, nint, uint, nuint> _connect;
        readonly delegate* unmanaged[Cdecl]<nint, nuint, void> _disconnect;
        readonly delegate* unmanaged[Cdecl]<nint, nuint, int> _isConnected;
        readonly delegate* unmanaged[Cdecl]<nint, nint> _ref;
        readonly delegate* unmanaged[Cdecl]<nint, void> _unref, _freeList;
        readonly delegate* unmanaged[Cdecl]<int, nint, nint, nint, uint> _idle;
        readonly delegate* unmanaged[Cdecl]<uint, int> _removeIdle;
        public Native(bool gtk4)
        {
            var windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            try
            {
                _gtk = Library.Load(windows ? gtk4 ? "libgtk-4-1.dll" : "libgtk-3-0.dll" : gtk4 ? "libgtk-4.so.1" : "libgtk-3.so.0");
                _object = Library.Load(windows ? "libgobject-2.0-0.dll" : "libgobject-2.0.so.0");
                _glib = Library.Load(windows ? "libglib-2.0-0.dll" : "libglib-2.0.so.0");
                _windows = (delegate* unmanaged[Cdecl]<nint>)Export(_gtk, "gtk_window_list_toplevels");
                if (gtk4) _toplevelModel = (delegate* unmanaged[Cdecl]<nint>)Export(_gtk, "gtk_window_get_toplevels");
                _active = (delegate* unmanaged[Cdecl]<nint, int>)Export(_gtk, "gtk_window_is_active");
                _widgetType = (delegate* unmanaged[Cdecl]<nuint>)Export(_gtk, "gtk_widget_get_type");
                _lookup = (delegate* unmanaged[Cdecl]<nint, nuint, uint>)Export(_object, "g_signal_lookup");
                _addHook = (delegate* unmanaged[Cdecl]<uint, uint, nint, nint, nint, nuint>)Export(_object, "g_signal_add_emission_hook");
                _removeHook = (delegate* unmanaged[Cdecl]<uint, nuint, void>)Export(_object, "g_signal_remove_emission_hook");
                _connect = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint, nint, uint, nuint>)Export(_object, "g_signal_connect_data");
                _disconnect = (delegate* unmanaged[Cdecl]<nint, nuint, void>)Export(_object, "g_signal_handler_disconnect");
                _isConnected = (delegate* unmanaged[Cdecl]<nint, nuint, int>)Export(_object, "g_signal_handler_is_connected");
                _ref = (delegate* unmanaged[Cdecl]<nint, nint>)Export(_object, "g_object_ref");
                _unref = (delegate* unmanaged[Cdecl]<nint, void>)Export(_object, "g_object_unref");
                _freeList = (delegate* unmanaged[Cdecl]<nint, void>)Export(_glib, "g_list_free");
                _idle = (delegate* unmanaged[Cdecl]<int, nint, nint, nint, uint>)Export(_glib, "g_idle_add_full");
                _removeIdle = (delegate* unmanaged[Cdecl]<uint, int>)Export(_glib, "g_source_remove");
                // StartWatching precedes construction of the first window. get_type alone
                // doesn't initialize the class and its signals; keep a class reference.
                _widgetClass = ((delegate* unmanaged[Cdecl]<nuint, nint>)Export(_object, "g_type_class_ref"))(_widgetType());
            }
            catch { Dispose(); throw; }
        }
        static nint Export(nint library, string name) => Library.Export(library, name);
        public nuint WidgetType() => _widgetType();
        public nint ToplevelModel() => _toplevelModel();
        public uint SignalLookup(string name, nuint type) { var text = Marshal.StringToCoTaskMemAnsi(name); try { return _lookup(text, type); } finally { Marshal.FreeCoTaskMem(text); } }
        public nuint AddHook(uint id, nint data) => _addHook(id, 0, Marshal.GetFunctionPointerForDelegate(MapCallback), data, 0);
        public void RemoveHook(uint id, nuint hook) => _removeHook(id, hook);
        public nuint Connect(nint window, string signal, nint callback, nint data)
        { var text = Marshal.StringToCoTaskMemAnsi(signal); try { return _connect(window, text, callback, data, 0, 0); } finally { Marshal.FreeCoTaskMem(text); } }
        public void Disconnect(nint window, nuint id)
        {
            // Our reference keeps the GObject valid, but GTK can have already
            // removed its handlers during destruction. All calls are on the
            // GTK thread, so no callback can race this check.
            if (id != 0 && _isConnected(window, id) != 0) _disconnect(window, id);
        }
        public void Ref(nint window) => _ref(window);
        public void Unref(nint window) => _unref(window);
        public bool Active(nint window) => _active(window) != 0;
        public HashSet<nint> Windows()
        {
            var list = _windows(); var result = new HashSet<nint>();
            try { for (var row = list; row != 0; row = Marshal.ReadIntPtr(row, IntPtr.Size)) result.Add(Marshal.ReadIntPtr(row)); }
            finally { _freeList(list); }
            return result;
        }
        public uint Idle(nint data) => _idle(200, Marshal.GetFunctionPointerForDelegate(IdleCallback), data, 0);
        public void RemoveIdle(uint id) => _removeIdle(id);
        public void Dispose()
        {
            if (_widgetClass != 0) { ((delegate* unmanaged[Cdecl]<nint, void>)Export(_object, "g_type_class_unref"))(_widgetClass); _widgetClass = 0; }
            if (_gtk != 0) { Library.Free(_gtk); _gtk = 0; }
            if (_object != 0) { Library.Free(_object); _object = 0; }
            if (_glib != 0) { Library.Free(_glib); _glib = 0; }
        }
        // netstandard2.0-compatible static ABI; no generated delegates/proxies.
        static class Library
        {
            static bool Windows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern nint LoadLibraryW(string name);
            [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true)] static extern nint GetProcAddress(nint library, string name);
            [DllImport("kernel32", ExactSpelling = true)] static extern int FreeLibrary(nint library);
            [DllImport("libdl.so.2")] static extern nint dlopen(string name, int flags);
            [DllImport("libdl.so.2")] static extern nint dlsym(nint library, string name);
            [DllImport("libdl.so.2")] static extern int dlclose(nint library);
            internal static nint Load(string name)
            { var value = Windows ? LoadLibraryW(name) : dlopen(name, 2); return value != 0 ? value : throw new DllNotFoundException(name); }
            internal static nint Export(nint library, string name)
            { var value = Windows ? GetProcAddress(library, name) : dlsym(library, name); return value != 0 ? value : throw new EntryPointNotFoundException(name); }
            internal static void Free(nint library) { if (Windows) FreeLibrary(library); else dlclose(library); }
        }
    }
}
