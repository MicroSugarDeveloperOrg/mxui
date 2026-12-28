using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>Static GIO client shared by GTK3/GTK4. I/O runs on a worker, never blocks GTK.
/// Signal callbacks use the GLib default context and an owned destroy-notify token.</summary>
internal sealed unsafe class PortalUiPreferenceClient : IDisposable
{
    readonly object _gate = new();
    readonly PortalUiPreferenceState _state = new();
    Action? _changed;
    nint _connection, _cancel;
    uint _settingsWatch, _ownerWatch;
    bool _stopped, _reading, _again;
    internal PortalUiPreferenceClient(Action changed) => _changed = changed;
    internal SystemUiPreferenceCapabilities Capabilities { get { lock (_gate) return _state.Capabilities; } }
    internal SystemUiPreferencesSnapshot Snapshot { get { lock (_gate) return _state.Snapshot; } }
    internal void Start() { _cancel = Native.CancellableNew(); RequestRefresh(); }
    internal void RequestRefresh()
    {
        nint cancel;
        lock (_gate)
        {
            if (_stopped || _cancel == 0) return;
            if (_reading) { _again = true; return; }
            _reading = true; cancel = Native.Ref(_cancel);
        }
        try { _ = Task.Run(() => Read(cancel)); }
        catch { Native.Unref(cancel); lock (_gate) _reading = false; throw; }
    }
    void Read(nint cancel)
    {
        nint connection = 0, error = 0, parameters = 0, reply = 0;
        try
        {
            connection = Native.BusGet(2, cancel, out error);
            if (connection == 0) { Reset(); return; }
            (long Contrast, long Motion) revision;
            lock (_gate)
            {
                if (_stopped) return;
                if (_connection == 0)
                {
                    _connection = Native.Ref(connection);
                    _settingsWatch = Subscribe(connection, "org.freedesktop.portal.Desktop", "org.freedesktop.portal.Settings", "SettingChanged", "/org/freedesktop/portal/desktop", "org.freedesktop.appearance", false);
                    _ownerWatch = Subscribe(connection, "org.freedesktop.DBus", "org.freedesktop.DBus", "NameOwnerChanged", "/org/freedesktop/DBus", "org.freedesktop.portal.Desktop", true);
                }
                revision = _state.Revision;
            }
            parameters = Native.Parameters();
            reply = Native.Call(connection, "org.freedesktop.portal.Desktop", "/org/freedesktop/portal/desktop", "org.freedesktop.portal.Settings", "ReadAll", parameters, 0, 0, 1500, cancel, out var callError);
            if (callError != 0) Native.ErrorFree(callError);
            uint? contrast = null, motion = null;
            if (reply != 0 && Native.Type(reply) == "(a{sa{sv}})")
            {
                var dictionary = Native.Child(reply, 0);
                try
                {
                    var appearance = Native.Lookup(dictionary, "org.freedesktop.appearance", 0);
                    if (appearance != 0)
                        try { if (Native.Type(appearance) == "a{sv}") { contrast = Native.LookupUInt(appearance, "contrast"); motion = Native.LookupUInt(appearance, "reduced-motion"); } }
                        finally { Native.VariantUnref(appearance); }
                }
                finally { Native.VariantUnref(dictionary); }
            }
            Action? changed;
            lock (_gate) { if (_stopped) return; _state.Read(contrast, motion, revision); changed = _changed; }
            changed?.Invoke();
        }
        catch (Exception exception) { Report(exception); Reset(); }
        finally
        {
            if (reply != 0) Native.VariantUnref(reply);
            if (parameters != 0) Native.VariantUnref(parameters);
            if (error != 0) Native.ErrorFree(error);
            if (connection != 0) Native.Unref(connection);
            Native.Unref(cancel);
            bool again; lock (_gate) { _reading = false; again = _again && !_stopped; _again = false; }
            if (again) RequestRefresh();
        }
    }
    uint Subscribe(nint connection, string sender, string iface, string member, string path, string arg, bool owner)
    {
        var handle = GCHandle.Alloc(new Subscription(this, owner));
        try
        {
            var id = Native.Subscribe(connection, sender, iface, member, path, arg, 0, SignalCallback, GCHandle.ToIntPtr(handle), FreeCallback);
            if (id == 0) throw new InvalidOperationException("Portal signal subscription failed.");
            return id;
        }
        catch { handle.Free(); throw; }
    }
    void Reset()
    {
        Action? changed;
        lock (_gate) { if (_stopped) return; _state.Reset(); changed = _changed; }
        try { changed?.Invoke(); } catch (Exception error) { Report(error); }
    }
    public void Dispose()
    {
        nint connection, cancel; uint settings, owner;
        lock (_gate)
        {
            if (_stopped) return; _stopped = true; _changed = null;
            connection = _connection; cancel = _cancel; settings = _settingsWatch; owner = _ownerWatch;
            _connection = _cancel = 0; _settingsWatch = _ownerWatch = 0;
        }
        if (cancel != 0) { Native.Cancel(cancel); Native.Unref(cancel); }
        if (connection != 0)
        {
            try { if (settings != 0) Native.Unsubscribe(connection, settings); }
            finally { try { if (owner != 0) Native.Unsubscribe(connection, owner); } finally { Native.Unref(connection); } }
        }
        // Do not close the shared session-bus connection; only our returned references are owned.
    }
    sealed record Subscription(PortalUiPreferenceClient Client, bool Owner);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void DestroyNotify(nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void SignalNotify(nint connection, nint sender, nint path, nint iface, nint member, nint parameters, nint data);
    static readonly DestroyNotify FreeCallback = FreeSubscription;
    static readonly SignalNotify SignalCallback = Signal;
    static void Report(Exception error) { try { System.Diagnostics.Trace.TraceError(error.ToString()); } catch { } }
    static void FreeSubscription(nint data) => GCHandle.FromIntPtr(data).Free();
    static void Signal(nint connection, nint sender, nint path, nint iface, nint member, nint parameters, nint data)
    {
        var subscription = (Subscription)GCHandle.FromIntPtr(data).Target!; var client = subscription.Client;
        try
        {
            lock (client._gate) if (client._stopped) return;
            if (subscription.Owner)
            {
                if (Native.Type(parameters) != "(sss)") return;
                var value = Native.Child(parameters, 2);
                try { if (Native.Text(value).Length == 0) client.Reset(); else client.RequestRefresh(); }
                finally { Native.VariantUnref(value); }
                return;
            }
            if (Native.Type(parameters) != "(ssv)") return;
            var ns = Native.Child(parameters, 0); var key = Native.Child(parameters, 1); var boxed = Native.Child(parameters, 2);
            try
            {
                var value = Native.VariantValue(boxed);
                try
                {
                    Action? changed;
                    lock (client._gate)
                    {
                        if (client._stopped || !client._state.Signal(Native.Text(ns), Native.Text(key), Native.UInt(value))) return;
                        changed = client._changed;
                    }
                    changed?.Invoke();
                }
                finally { Native.VariantUnref(value); }
            }
            finally { Native.VariantUnref(ns); Native.VariantUnref(key); Native.VariantUnref(boxed); }
        }
        catch (Exception error) { Report(error); }
    }
    static class Native
    {
        const string Gio = "libgio-2.0.so.0", Glib = "libglib-2.0.so.0", GObject = "libgobject-2.0.so.0";
        [DllImport(Gio, EntryPoint = "g_cancellable_new")] internal static extern nint CancellableNew();
        [DllImport(Gio, EntryPoint = "g_cancellable_cancel")] internal static extern void Cancel(nint value);
        [DllImport(GObject, EntryPoint = "g_object_ref")] internal static extern nint Ref(nint value);
        [DllImport(GObject, EntryPoint = "g_object_unref")] internal static extern void Unref(nint value);
        [DllImport(Gio, EntryPoint = "g_bus_get_sync")] internal static extern nint BusGet(int bus, nint cancel, out nint error);
        [DllImport(Gio, EntryPoint = "g_dbus_connection_call_sync")]
        internal static extern nint Call(nint connection, [MarshalAs(UnmanagedType.LPStr)] string bus, [MarshalAs(UnmanagedType.LPStr)] string path,
            [MarshalAs(UnmanagedType.LPStr)] string iface, [MarshalAs(UnmanagedType.LPStr)] string method, nint parameters, nint replyType, uint flags, int timeout, nint cancel, out nint error);
        [DllImport(Gio, EntryPoint = "g_dbus_connection_signal_subscribe")]
        internal static extern uint Subscribe(nint connection, [MarshalAs(UnmanagedType.LPStr)] string sender, [MarshalAs(UnmanagedType.LPStr)] string iface,
            [MarshalAs(UnmanagedType.LPStr)] string member, [MarshalAs(UnmanagedType.LPStr)] string path, [MarshalAs(UnmanagedType.LPStr)] string arg, uint flags,
            SignalNotify callback, nint data, DestroyNotify destroy);
        [DllImport(Gio, EntryPoint = "g_dbus_connection_signal_unsubscribe")] internal static extern void Unsubscribe(nint connection, uint id);
        [DllImport(Glib, EntryPoint = "g_error_free")] internal static extern void ErrorFree(nint value);
        [DllImport(Glib, EntryPoint = "g_variant_unref")] internal static extern void VariantUnref(nint value);
        [DllImport(Glib, EntryPoint = "g_variant_ref_sink")] static extern nint RefSink(nint value);
        [DllImport(Glib, EntryPoint = "g_variant_new_strv")] static extern nint Strv(nint[] values, nint count);
        [DllImport(Glib, EntryPoint = "g_variant_new_tuple")] static extern nint Tuple(nint[] values, nuint count);
        [DllImport(Glib, EntryPoint = "g_variant_get_type_string")] static extern nint TypeString(nint value);
        [DllImport(Glib, EntryPoint = "g_variant_get_string")] static extern nint String(nint value, out nuint length);
        [DllImport(Glib, EntryPoint = "g_variant_get_uint32")] static extern uint UInt32(nint value);
        [DllImport(Glib, EntryPoint = "g_variant_get_child_value")] internal static extern nint Child(nint value, nuint index);
        [DllImport(Glib, EntryPoint = "g_variant_get_variant")] internal static extern nint VariantValue(nint value);
        [DllImport(Glib, EntryPoint = "g_variant_lookup_value")] internal static extern nint Lookup(nint dictionary, [MarshalAs(UnmanagedType.LPStr)] string key, nint type);
        // These are protocol identifiers/signatures, all ASCII (also valid UTF-8).
        internal static string Type(nint value) => Marshal.PtrToStringAnsi(TypeString(value)) ?? "";
        internal static string Text(nint value) => Marshal.PtrToStringAnsi(String(value, out _)) ?? "";
        internal static uint? UInt(nint value) => Type(value) == "u" ? UInt32(value) : null;
        internal static uint? LookupUInt(nint dictionary, string key)
        { var value = Lookup(dictionary, key, 0); if (value == 0) return null; try { return UInt(value); } finally { VariantUnref(value); } }
        internal static nint Parameters()
        {
            var name = Marshal.StringToCoTaskMemAnsi("org.freedesktop.appearance");
            try { return RefSink(Tuple(new[] { Strv(new[] { name }, 1) }, 1)); }
            finally { Marshal.FreeCoTaskMem(name); }
        }
    }
}
