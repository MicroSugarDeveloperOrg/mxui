using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    // Native fixtures only. No GtkSharp or application handlers are loaded by this executable.
    [LibraryImport("libgtk-3.so.0")] private static partial IntPtr gtk_label_new(IntPtr text);
    [LibraryImport("libgtk-3.so.0")] private static partial IntPtr gtk_event_box_new();
    [LibraryImport("libgtk-3.so.0")] private static partial void gtk_container_add(IntPtr parent, IntPtr child);
    [LibraryImport("libgtk-3.so.0")] private static partial void gtk_container_remove(IntPtr parent, IntPtr child);
    [LibraryImport("libglib-2.0.so.0", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr g_error_new_literal(uint domain, int code, string message);

    private static int finalized;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Finalized(IntPtr data, IntPtr obj) => finalized++;

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException(name);
    }

    private static void Reject(Action call)
    {
        try { call(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Wrong thread accepted");
    }

    private static void Lease(NativeOwnership ownership, bool floating)
    {
        int before = finalized;
        IntPtr raw = gtk_label_new(IntPtr.Zero);
        if (!floating) Abi.g_object_ref_sink(raw);
        Check((Abi.g_object_is_floating(raw) != 0) == floating, "initial state");
        Abi.g_object_weak_ref(raw, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Finalized, IntPtr.Zero);
        if (floating && ownership == NativeOwnership.Borrowed)
        {
            try
            {
                using var invalid = Widget.FromHandle(raw, ownership);
                throw new Exception("Borrowed floating reference was accepted");
            }
            catch (ArgumentException ex) when (ex.Message.Contains("Transfer", StringComparison.Ordinal)) { }
            Check(Abi.g_object_is_floating(raw) != 0, "rejection changed floating flag");
            Abi.g_object_ref_sink(raw);
            Abi.g_object_unref(raw);
            Check(finalized == before + 1, "rejection retained a reference");
            Console.WriteLine("Borrowed floating=True: rejected, caller reference unchanged and released");
            return;
        }
        using var widget = Widget.FromHandle(raw, ownership);
        Check(Abi.g_object_is_floating(raw) == 0, "sink");
        Task.Run(() =>
        {
            Reject(() => Widget.FromHandle(raw, NativeOwnership.Borrowed));
            Reject(() => _ = widget.Handle);
            Reject(widget.Dispose);
        }).GetAwaiter().GetResult();
        var host = Abi.g_object_ref_sink(gtk_event_box_new());
        gtk_container_add(host, widget.Handle);
        Check(Abi.gtk_widget_get_parent(widget.Handle) == host, "parent");
        if (floating)
        {
            widget.Dispose();
            widget.Dispose();
            Check(finalized == before, "container lost child");
            Abi.g_object_unref(host);
            Check(finalized == before + 1, "floating transfer leaked after container destruction");
            Console.WriteLine("Transfer floating=True: container destruction released last reference");
            return;
        }
        gtk_container_remove(host, widget.Handle);
        Abi.g_object_unref(host);
        widget.Dispose();
        widget.Dispose();
        if (ownership == NativeOwnership.Borrowed)
        {
            Check(finalized == before, "lost caller reference");
            Abi.g_object_unref(raw);
        }
        Check(finalized == before + 1, "one finalization");
        Console.WriteLine($"{ownership} floating={floating}: attach, detach, wrong thread, double Dispose, finalization OK");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference NotifyLifetime(bool disconnect)
    {
        var raw = Abi.g_object_ref_sink(gtk_label_new(IntPtr.Zero));
        var count = 0;
        var errors = 0;
        var observer = new Callbacks.Operation((source, spec) =>
        {
            if (source == raw && spec != IntPtr.Zero) count++;
            throw new InvalidOperationException();
        }, _ => errors++);
        var weak = new WeakReference(observer);
        var id = Callbacks.ConnectNotify(raw, "width-request", observer);
        Check(id != UIntPtr.Zero, "connect");
        Abi.gtk_widget_set_size_request(raw, 42, -1);
        Check(count == 1 && errors == 1, "signal exception boundary");
        if (disconnect)
        {
            Abi.g_signal_handler_disconnect(raw, id);
            Abi.gtk_widget_set_size_request(raw, 43, -1);
            Check(count == 1, "disconnect");
        }
        Abi.g_object_unref(raw);
        return weak;
    }

    private static void Main()
    {
        GtkThread.Initialize();
        TextAndRegions();
        WidgetStyles();
        SettingsAndMetadata();
        MonitorGeometry();
        EntryAndLabel();
        MenusAndDialogs();
        Images();
        Scrolling();
        Popovers();
        DragTargetList();
        WindowGeometry();
        NativeTitleBar();
        NativePointer();
        WindowSignals();
        NativeWidgetLayout();
        NativeSurface();
        AccessibleSurface();
        VerifyLayoutContainer();
        FixedAndPreview();
        Picker();
        if (Environment.GetEnvironmentVariable("MXUI_GTK_PRIVATE_CLIPBOARD") == "1") ClipboardRoundTrip();
        MainContext();
        TransientWindowAndNestedLoop();
        Controls();
        Controls();
        foreach (var ownership in new[] { NativeOwnership.Borrowed, NativeOwnership.Transfer })
            foreach (bool floating in new[] { false, true }) Lease(ownership, floating);
        foreach (var disconnect in new[] { false, true })
        {
            var observer = NotifyLifetime(disconnect);
            GC.Collect();
            Check(!observer.IsAlive, "observer retained");
            Console.WriteLine($"notify disconnect={disconnect}: observer released");
        }
        fixed (byte* name = Utf8.Terminated("属性😀"))
            Check(Utf8.Read((IntPtr)name) == "属性😀" && name[10] == 0, "UTF-8 round trip");
        var error = g_error_new_literal(1, 1, "错误");
        Check(Callbacks.TakeError(ref error) == "错误" && Callbacks.TakeError(ref error) == null, "owned GError");
        int failures = 0;
        var op = new Callbacks.Operation((_, _) => throw new InvalidOperationException(), _ => failures++);
        var callback = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)Callbacks.AsyncReady;
        callback(IntPtr.Zero, IntPtr.Zero, Callbacks.Retain(op));
        Check(failures == 1, "callback boundary");
        Console.WriteLine("GError and async boundary OK");
        Check(Abi.webkit_web_view_get_type() != UIntPtr.Zero, "WebKit GType");
        Console.WriteLine(WebKitAbi.Use41 ? "WebKit2GTK 4.1" : "WebKit2GTK 4.0");
        if (Environment.GetEnvironmentVariable("MXUI_GTK_GL_TEST") == "1") GlRendering();
        if (Environment.GetEnvironmentVariable("MXUI_GTK_WEBVIEW_TEST_URI") is { Length: > 0 } uri)
        {
            Browser(uri);
            Browser(uri);
        }
    }
}
