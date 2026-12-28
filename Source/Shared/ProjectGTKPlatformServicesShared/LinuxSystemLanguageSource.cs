using System.Runtime.InteropServices;
using MicroSugar.Mxui.Localization;
namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>AccountsService/localed D-Bus notifications plus KDE/session locale files.
/// No polling, subprocess, setlocale or process environment mutation. Native buses are borrowed.</summary>
internal sealed class LinuxSystemLanguageSource : PlatformSystemLanguageSource
{
    private const string LocaleInterface = "org.freedesktop.locale1";
    private readonly List<FileSystemWatcher> _files = new();
    private readonly object _nativeGate = new();
    private readonly List<(nint Proxy, nuint Properties, nuint Owner)> _proxies = new();
    private bool _stopped;
    private string? _account, _system;
    private nint _cancel, _localeProxy, _localeReadCancel;
    private ulong _localeRevision;
    private readonly string _config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
    protected override string? ReadLanguage()
    {
        var kde = ReadFile(Path.Combine(_config, "plasma-localerc"), true);
        if (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")?.IndexOf("KDE", StringComparison.OrdinalIgnoreCase) >= 0 && kde is not null) return kde;
        string? account, system; lock (_nativeGate) { account = _account; system = _system; }
        return account ?? kde ?? ReadFile(Path.Combine(_config, "locale.conf"), false) ?? system ??
            ReadFile("/etc/locale.conf", false) ?? ReadFile("/etc/default/locale", false) ??
            LinuxLanguagePreferences.FromAssignments(new[]{"LANGUAGE="+Environment.GetEnvironmentVariable("LANGUAGE"),"LC_ALL="+Environment.GetEnvironmentVariable("LC_ALL"),
                "LC_MESSAGES="+Environment.GetEnvironmentVariable("LC_MESSAGES"),"LANG="+Environment.GetEnvironmentVariable("LANG")});
    }
    private string? ReadFile(string path, bool kde)
    {
        try { if (!File.Exists(path) || new FileInfo(path).Length > 65536) return null; var lines = File.ReadAllLines(path); return kde ? LinuxLanguagePreferences.FromKde(lines) : LinuxLanguagePreferences.FromAssignments(lines); }
        catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
    }
    protected override void StartCore()
    {
        foreach (var directory in new[] { _config, "/etc", "/etc/default" }.Distinct(StringComparer.Ordinal))
        {
            if (!Directory.Exists(directory)) continue;
            FileSystemWatcher? watcher = null;
            try
            {
                watcher = new FileSystemWatcher(directory) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
                watcher.Changed += FileChanged;
                watcher.Created += FileChanged;
                watcher.Deleted += FileChanged;
                watcher.Renamed += FileChanged;
                watcher.EnableRaisingEvents = true;
                _files.Add(watcher);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException ||
                error is ArgumentException && !Directory.Exists(directory))
            {
                watcher?.Dispose();
                // Locale files can still be read without inotify. Keep other watchers and the bus active.
                Report(error);
            }
        }
        // Bus activation and reads must never stall the GTK UI thread.
        _ = Task.Run(OpenBuses);
    }
    private void FileChanged(object sender, FileSystemEventArgs args)
    {
        if (args.Name is "locale.conf" or "locale" or "plasma-localerc" || args is RenamedEventArgs renamed && renamed.OldName is "locale.conf" or "locale" or "plasma-localerc") Refresh();
    }
    private void OpenBuses()
    {
        try
        {
            lock (_nativeGate) { if (_stopped) return; _cancel = Native.g_cancellable_new(); }
            Open("org.freedesktop.Accounts", FindAccountPath(), "org.freedesktop.Accounts.User");
            Open(LocaleInterface, "/org/freedesktop/locale1", LocaleInterface);
        }
        catch (Exception error) { Report(error); }
        finally { lock (_nativeGate) { if (_cancel != 0) { Native.g_object_unref(_cancel); _cancel = 0; } } }
    }
    private string FindAccountPath()
    {
        var uid=Native.getuid();var fallback="/org/freedesktop/Accounts/User"+uid.ToString(System.Globalization.CultureInfo.InvariantCulture);
        nint cancel;lock(_nativeGate){if(_stopped)return fallback;cancel=_cancel;}
        var bus=Native.g_bus_get_sync(1,cancel,out var error);if(error!=0)Native.g_error_free(error);if(bus==0)return fallback;
        nint parameters=0,reply=0;
        try
        {
            parameters=Native.g_variant_ref_sink(Native.g_variant_new_tuple(new[]{Native.g_variant_new_int64(uid)},1));
            reply=Native.g_dbus_connection_call_sync(bus,"org.freedesktop.Accounts","/org/freedesktop/Accounts","org.freedesktop.Accounts","FindUserById",parameters,0,1,1500,cancel,out error);
            if(error!=0)Native.g_error_free(error);if(reply==0||Type(reply)!="(o)")return fallback;
            var path=Native.g_variant_get_child_value(reply,0);try{return Text(path);}finally{Native.g_variant_unref(path);}
        }
        finally{if(reply!=0)Native.g_variant_unref(reply);if(parameters!=0)Native.g_variant_unref(parameters);Native.g_object_unref(bus);}
    }
    private void Open(string service, string path, string iface)
    {
        nint cancel; lock (_nativeGate) { if (_stopped) return; cancel = _cancel; }
        var proxy = Native.g_dbus_proxy_new_for_bus_sync(1, 4, 0, service, path, iface, cancel, out var error);
        if (error != 0) Native.g_error_free(error);
        if (proxy == 0) return;
        lock (_nativeGate)
        {
            if (_stopped) { Native.g_object_unref(proxy); return; }
            nuint properties=0, owner=0;
            try
            {
                properties=Connect(proxy,"g-properties-changed",Marshal.GetFunctionPointerForDelegate(PropertiesCallback));
                owner=Connect(proxy,"notify::g-name-owner",Marshal.GetFunctionPointerForDelegate(OwnerCallback));
                UpdateCached(proxy);
                _proxies.Add((proxy, properties, owner));
                if (iface == LocaleInterface) _localeProxy = proxy;
            }
            catch
            {
                if(properties!=0)Native.g_signal_handler_disconnect(proxy,properties);
                if(owner!=0)Native.g_signal_handler_disconnect(proxy,owner);
                Native.g_object_unref(proxy);throw;
            }
        }
        Refresh();
    }
    private nuint Connect(nint proxy, string signal, nint callback)
    {
        var handle = GCHandle.Alloc(this);
        var id = Native.g_signal_connect_data(proxy, signal, callback, GCHandle.ToIntPtr(handle), FreeCallback, 0);
        if (id == 0) { handle.Free(); throw new InvalidOperationException("Language signal subscription failed."); }
        return id;
    }
    private void UpdateCached(nint proxy)
    {
        if(Marshal.PtrToStringAnsi(Native.g_dbus_proxy_get_interface_name(proxy))=="org.freedesktop.Accounts.User")
        {
            _account=null;var account=Native.g_dbus_proxy_get_cached_property(proxy,"Language");
            if(account!=0)try{if(Type(account)=="s")_account=SystemLanguageTags.Parse(Text(account))?.Name;}finally{Native.g_variant_unref(account);}
            return;
        }
        var locales = Native.g_dbus_proxy_get_cached_property(proxy, "Locale");
        if (locales == 0)
        {
            _system = null;
            return;
        }
        try { _system = ParseLocale(locales); }
        finally { Native.g_variant_unref(locales); }
    }

    private static string? ParseLocale(nint locales)
    {
        if (Type(locales) != "as") return null;
        var values = new List<string>();
        var count = Native.g_variant_n_children(locales);
        for (nuint i = 0; i < count && i < 128; i++)
        {
            var child = Native.g_variant_get_child_value(locales, i);
            try { values.Add(Text(child)); }
            finally { Native.g_variant_unref(child); }
        }
        return LinuxLanguagePreferences.FromAssignments(values);
    }

    private static string? ReadLocale(nint proxy, nint cancel)
    {
        var parameters = Native.g_variant_new_tuple(
            new[] { Native.g_variant_new_string(LocaleInterface), Native.g_variant_new_string("Locale") }, 2);
        var reply = Native.g_dbus_proxy_call_sync(proxy, "org.freedesktop.DBus.Properties.Get",
            parameters, 1, 1500, cancel, out var error); // G_DBUS_CALL_FLAGS_NO_AUTO_START
        if (error != 0) Native.g_error_free(error);
        if (reply == 0) return null;
        try
        {
            if (Type(reply) != "(v)") return null;
            var variant = Native.g_variant_get_child_value(reply, 0);
            try
            {
                var locales = Native.g_variant_get_variant(variant);
                try { return ParseLocale(locales); }
                finally { Native.g_variant_unref(locales); }
            }
            finally { Native.g_variant_unref(variant); }
        }
        finally { Native.g_variant_unref(reply); }
    }

    private void RefreshLocale(nint proxy, nint cancel)
    {
        try
        {
            while (true)
            {
                ulong revision;
                lock (_nativeGate)
                {
                    if (_stopped) return;
                    revision = _localeRevision;
                }

                var language = ReadLocale(proxy, cancel);
                lock (_nativeGate)
                {
                    if (_stopped) return;
                    if (_localeRevision != revision) continue;
                    _system = language;
                    _localeReadCancel = 0;
                }
                Refresh();
                return;
            }
        }
        catch (Exception error) { Report(error); }
        finally
        {
            lock (_nativeGate)
            {
                if (_localeReadCancel == cancel) _localeReadCancel = 0;
            }
            Native.g_object_unref(cancel);
            Native.g_object_unref(proxy);
        }
    }

    private static string? Type(nint value)=>Marshal.PtrToStringAnsi(Native.g_variant_get_type_string(value));
    private static string Text(nint value) => Marshal.PtrToStringAnsi(Native.g_variant_get_string(value, out _)) ?? "";
    private void Signal(nint proxy)
    {
        try
        {
            lock (_nativeGate)
            {
                if (_stopped) return;
                if (proxy == _localeProxy)
                {
                    // A locale1 change signal can carry an empty or stale Locale value.
                    // Read the current property on a worker and discard superseded replies.
                    _localeRevision++;
                    if (_localeReadCancel == 0)
                    {
                        var cancel = _localeReadCancel = Native.g_cancellable_new();
                        Native.g_object_ref(proxy);
                        _ = Task.Run(() => RefreshLocale(proxy, cancel));
                    }
                    return;
                }
                UpdateCached(proxy);
            }
            Refresh();
        }
        catch (Exception error) { Report(error); }
    }
    protected override void StopCore()
    {
        foreach (var watcher in _files) watcher.Dispose(); _files.Clear();
        lock (_nativeGate)
        {
            _stopped = true; if (_cancel != 0) Native.g_cancellable_cancel(_cancel);
            if (_localeReadCancel != 0) Native.g_cancellable_cancel(_localeReadCancel);
            foreach (var item in _proxies)
            { Native.g_signal_handler_disconnect(item.Proxy, item.Properties); Native.g_signal_handler_disconnect(item.Proxy, item.Owner); Native.g_object_unref(item.Proxy); }
            _proxies.Clear();
        }
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void PropertiesSignal(nint proxy, nint changed, nint invalidated, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void OwnerSignal(nint proxy, nint spec, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void ClosureNotify(nint data, nint closure);
    private static readonly PropertiesSignal PropertiesCallback = (proxy, _, _, data) => ((LinuxSystemLanguageSource)GCHandle.FromIntPtr(data).Target!).Signal(proxy);
    private static readonly OwnerSignal OwnerCallback = (proxy, _, data) => ((LinuxSystemLanguageSource)GCHandle.FromIntPtr(data).Target!).Signal(proxy);
    private static readonly ClosureNotify FreeCallback = (data, _) => GCHandle.FromIntPtr(data).Free();
    private static class Native
    {
        [DllImport("libgio-2.0.so.0")] internal static extern nint g_bus_get_sync(int type,nint cancel,out nint error);
        [DllImport("libgio-2.0.so.0",CharSet=CharSet.Ansi)] internal static extern nint g_dbus_connection_call_sync(nint connection,string name,string path,string iface,string method,nint parameters,nint replyType,int flags,int timeout,nint cancel,out nint error);
        [DllImport("libglib-2.0.so.0")] internal static extern nint g_variant_new_int64(long value);
        [DllImport("libglib-2.0.so.0", CharSet = CharSet.Ansi)] internal static extern nint g_variant_new_string(string value);
        [DllImport("libglib-2.0.so.0")] internal static extern nint g_variant_get_variant(nint value);
        [DllImport("libglib-2.0.so.0")] internal static extern nint g_variant_new_tuple([In] nint[] children,nuint count);
        [DllImport("libglib-2.0.so.0")] internal static extern nint g_variant_ref_sink(nint value);
        [DllImport("libc")] internal static extern uint getuid();
        [DllImport("libgio-2.0.so.0")] internal static extern nint g_cancellable_new();
        [DllImport("libgio-2.0.so.0")] internal static extern void g_cancellable_cancel(nint value);
        [DllImport("libgio-2.0.so.0", CharSet = CharSet.Ansi)] internal static extern nint g_dbus_proxy_new_for_bus_sync(int bus, int flags, nint info, string name, string path, string iface, nint cancel, out nint error);
        [DllImport("libgio-2.0.so.0", CharSet = CharSet.Ansi)] internal static extern nint g_dbus_proxy_get_cached_property(nint proxy, string name);
        [DllImport("libgio-2.0.so.0", CharSet = CharSet.Ansi)] internal static extern nint g_dbus_proxy_call_sync(nint proxy, string method, nint parameters, int flags, int timeout, nint cancel, out nint error);
        [DllImport("libgobject-2.0.so.0")] internal static extern nint g_object_ref(nint value);
        [DllImport("libgobject-2.0.so.0")] internal static extern void g_object_unref(nint value);
        [DllImport("libgobject-2.0.so.0", CharSet = CharSet.Ansi)] internal static extern nuint g_signal_connect_data(nint obj, string signal, nint callback, nint data, ClosureNotify destroy, int flags);
        [DllImport("libgobject-2.0.so.0")] internal static extern void g_signal_handler_disconnect(nint obj, nuint id);
        [DllImport("libglib-2.0.so.0")] internal static extern void g_error_free(nint error);
        [DllImport("libgio-2.0.so.0")] internal static extern nint g_dbus_proxy_get_interface_name(nint proxy);
        [DllImport("libglib-2.0.so.0")] internal static extern nint g_variant_get_type_string(nint value);
        [DllImport("libglib-2.0.so.0")] internal static extern void g_variant_unref(nint variant);
        [DllImport("libglib-2.0.so.0")] internal static extern nint g_variant_get_string(nint value, out nuint length);
        [DllImport("libglib-2.0.so.0")] internal static extern nuint g_variant_n_children(nint value);
        [DllImport("libglib-2.0.so.0")] internal static extern nint g_variant_get_child_value(nint value, nuint index);
    }
}
