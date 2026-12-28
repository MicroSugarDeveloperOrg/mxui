global using Gtk = MicroSugar.Mxui.GTK.Native.Gtk;
using System;
using System.Collections.Generic;
using MicroSugar.Mxui.GTK.Native.Gtk;

namespace MicroSugar.Mxui.GTK;

internal sealed class GtkPlatformView<T> : PlatformView<T> where T : Widget
{
    internal GtkPlatformView(T native) : base(native, native.Handle, native.Dispose)
    {
        if (native is Native.Gtk.Window) GtkPeers.Register(native);
        native.DisposeOnDestroy(GtkPeers.Report);
    }
}

internal static class GtkPeers
{
    // Only frame hosts and toplevels need reverse lookup. GTK owns no managed root.
    private static readonly Dictionary<IntPtr, WeakReference<Widget>> Registered = new();

    internal static void Register(Widget widget)
    {
        var handle = widget.Handle;
        var entry = new WeakReference<Widget>(widget);
        Registered[handle] = entry;
        widget.Connect("destroy", () =>
        {
            if (Registered.TryGetValue(handle, out var current) && current == entry)
                Registered.Remove(handle);
        }, Report);
    }

    internal static Widget? Find(IntPtr handle) =>
        Registered.TryGetValue(handle, out var entry) && entry.TryGetTarget(out var widget) &&
        widget.LiveHandle == handle ? widget : null;

    internal static TPeer? Peer<TPeer>(this IPlatformView? view) where TPeer : Widget =>
        view?.View as TPeer;

    internal static Widget? Parent(Widget view) => Find(Native.Abi.gtk_widget_get_parent(view.Handle));

    internal static void RemoveFromParent(Widget child)
    {
        var parent = Native.Abi.gtk_widget_get_parent(child.Handle);
        if (parent != IntPtr.Zero) Native.Abi.gtk_container_remove(parent, child.Handle);
    }

    internal static Native.Gtk.Window? TopLevel(Widget view) =>
        Find(Native.Abi.gtk_widget_get_toplevel(view.Handle)) as Native.Gtk.Window;

    internal static IntPtr Surface(Widget? view) =>
        view is null || view.LiveHandle == IntPtr.Zero ? IntPtr.Zero : Native.Abi.gtk_widget_get_window(view.Handle);

    internal static void Report(Exception error) => System.Diagnostics.Trace.TraceError(error.ToString());
}

/// <summary>Creates Mxui carriers for GTK widgets.</summary>
public static class NativeView
{
    /// <summary>Transfers the widget lease to the carrier.</summary>
    public static PlatformView<T> Create<T>(T widget) where T : Widget => new GtkPlatformView<T>(widget);
}
