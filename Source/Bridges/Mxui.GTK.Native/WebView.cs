using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace MicroSugar.Mxui.GTK.Native.WebKit;

/// <summary>One GTK-thread lease on a WebKit2GTK view, using the process-selected ABI.</summary>
public sealed unsafe class WebView : Gtk.Widget
{
    public WebView() : base(Create(Abi.webkit_web_view_new), NativeOwnership.Transfer)
    {
        Abi.gtk_widget_set_valign(Handle, (int)Gtk.Align.Start);
        Abi.gtk_widget_set_halign(Handle, (int)Gtk.Align.Start);
        VerticalExpand = HorizontalExpand = false;
    }

    /// <summary>Keep the returned subscription alive until disconnected on the GTK thread.
    /// Error and decision pointers are borrowed only during the callback.</summary>
    public IDisposable Subscribe(Action<int> loadChanged, Func<int, string?, IntPtr, bool> loadFailed,
        Func<IntPtr, int, bool> decidePolicy, Action propertyChanged, Action<Exception> error) =>
        new WebSignals(this,
            loadChanged ?? throw new ArgumentNullException(nameof(loadChanged)),
            loadFailed ?? throw new ArgumentNullException(nameof(loadFailed)),
            decidePolicy ?? throw new ArgumentNullException(nameof(decidePolicy)),
            propertyChanged ?? throw new ArgumentNullException(nameof(propertyChanged)),
            error ?? throw new ArgumentNullException(nameof(error)));

    private WebView(IntPtr handle, NativeOwnership ownership) : base(Validate(handle), ownership) { }
    public static new WebView FromHandle(IntPtr handle, NativeOwnership ownership) => new(handle, ownership);
    private static IntPtr Validate(IntPtr handle)
    {
        GtkThread.Check();
        if (handle == IntPtr.Zero || Abi.g_type_check_instance_is_a(handle, Abi.webkit_web_view_get_type()) == 0)
            throw new ArgumentException("Expected a WebKitWebView.", nameof(handle));
        return handle;
    }

    /// <summary>Read a borrowed WebKit navigation decision during its policy callback.</summary>
    public static string? GetNavigationUri(IntPtr decision)
    {
        GtkThread.Check();
        if (decision == IntPtr.Zero) throw new ArgumentNullException(nameof(decision));
        var action = Abi.webkit_navigation_policy_decision_get_navigation_action(decision);
        var request = action == IntPtr.Zero ? IntPtr.Zero : Abi.webkit_navigation_action_get_request(action);
        return request == IntPtr.Zero ? null : Utf8.Read(Abi.webkit_uri_request_get_uri(request));
    }

    /// <summary>Reject a borrowed decision during its policy callback.</summary>
    public static void IgnorePolicyDecision(IntPtr decision)
    {
        GtkThread.Check();
        if (decision == IntPtr.Zero) throw new ArgumentNullException(nameof(decision));
        Abi.webkit_policy_decision_ignore(decision);
    }

    public static uint NetworkErrorDomain => Abi.webkit_network_error_quark();

    public string? Uri => Utf8.Read(Abi.webkit_web_view_get_uri(Handle));
    public string? Title => Utf8.Read(Abi.webkit_web_view_get_title(Handle));
    public bool IsLoading => Abi.webkit_web_view_is_loading(Handle) != 0;
    public double EstimatedLoadProgress => Abi.webkit_web_view_get_estimated_load_progress(Handle);
    public bool CanGoBack() => Abi.webkit_web_view_can_go_back(Handle) != 0;
    public bool CanGoForward() => Abi.webkit_web_view_can_go_forward(Handle) != 0;
    public void GoBack() => Abi.webkit_web_view_go_back(Handle);
    public void GoForward() => Abi.webkit_web_view_go_forward(Handle);
    public void Reload() => Abi.webkit_web_view_reload(Handle);
    public void StopLoading() => Abi.webkit_web_view_stop_loading(Handle);
    public void LoadUri(string uri)
    {
        fixed (byte* p = Utf8.Terminated(uri)) Abi.webkit_web_view_load_uri(Handle, (IntPtr)p);
    }

    public void LoadHtml(string html, string? baseUri = null)
    {
        fixed (byte* p = Utf8.Terminated(html))
        fixed (byte* b = baseUri == null ? null : Utf8.Terminated(baseUri))
            Abi.webkit_web_view_load_html(Handle, (IntPtr)p, (IntPtr)b);
    }

    public (double Red, double Green, double Blue, double Alpha) GetBackground()
    {
        double* color = stackalloc double[4];
        Abi.webkit_web_view_get_background_color(Handle, (IntPtr)color);
        return (color[0], color[1], color[2], color[3]);
    }

    public void SetBackground(double red, double green, double blue, double alpha)
    {
        double* color = stackalloc double[4] { red, green, blue, alpha };
        Abi.webkit_web_view_set_background_color(Handle, (IntPtr)color);
    }

    // The source argument is kept alive by GAsyncResult, even after the view was detached.
    private Task<T?> Begin<T>(Action<IntPtr, IntPtr> start, Func<IntPtr, IntPtr, T?> finish) where T : class
    {
        var view = Handle;
        var result = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var token = Callbacks.Retain(new Callbacks.Operation(
            (source, response) => result.TrySetResult(finish(source, response)),
            error => result.TrySetException(error)));
        try { start(view, token); }
        catch { GCHandle.FromIntPtr(token).Free(); throw; }
        return result.Task;
    }

    public Task<string?> EvaluateScriptAsync(string script) => Begin<string>((view, token) =>
    {
        fixed (byte* p = Utf8.Terminated(script))
            Abi.webkit_web_view_run_javascript(view, (IntPtr)p, IntPtr.Zero, Callbacks.AsyncReady, token);
    }, FinishScript);

    private static string? FinishScript(IntPtr view, IntPtr response)
    {
        IntPtr error = IntPtr.Zero;
        var result = Abi.webkit_web_view_run_javascript_finish(view, response, (IntPtr)(&error));
        try
        {
            if (Callbacks.TakeError(ref error) is string message) throw new InvalidOperationException(message);
            if (result == IntPtr.Zero) return null;
            var value = Abi.webkit_javascript_result_get_js_value(result);
            if (value == IntPtr.Zero) return null;
            var json = Abi.jsc_value_to_json(value, 0);
            try { return Utf8.Read(json); }
            finally { Abi.g_free(json); }
        }
        finally { if (result != IntPtr.Zero) Abi.webkit_javascript_result_unref(result); }
    }

    public Task<byte[]?> SnapshotAsync() => Begin<byte[]>((view, token) =>
        Abi.webkit_web_view_get_snapshot(view, 0, 0, IntPtr.Zero, Callbacks.AsyncReady, token), FinishSnapshot);

    private static byte[]? FinishSnapshot(IntPtr view, IntPtr response)
    {
        IntPtr error = IntPtr.Zero;
        var surface = Abi.webkit_web_view_get_snapshot_finish(view, response, (IntPtr)(&error));
        try
        {
            if (Callbacks.TakeError(ref error) != null || surface == IntPtr.Zero) return null;
            var path = Path.GetTempFileName();
            try
            {
                fixed (byte* p = Utf8.Terminated(path))
                    return Abi.cairo_surface_write_to_png(surface, (IntPtr)p) == 0 ? File.ReadAllBytes(path) : null;
            }
            finally { File.Delete(path); }
        }
        finally { if (surface != IntPtr.Zero) Abi.cairo_surface_destroy(surface); }
    }
}
