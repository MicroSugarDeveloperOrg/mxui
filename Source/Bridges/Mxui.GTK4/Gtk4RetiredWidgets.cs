using System.Runtime.InteropServices;
using GtkWidget = Gtk.Widget;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// Widgets that have left the tree are destroyed on the UI thread. GirCore copies the arguments of every signal,
/// the sender among them, and drops the copies on the finalizer thread. When such a copy holds the last reference, GTK
/// tears the whole subtree down there. One more reference per widget, held here, prevents that: it is released on the UI
/// thread once nothing but the widget's own wrapper is left. UI thread only.
/// </summary>
internal static class Gtk4RetiredWidgets
{
    private static readonly HashSet<nint> Held = new();
    private static readonly List<nint> Ready = new();
    private static int _watching;

    internal static int Count => Held.Count;

    /// <summary>Call before <paramref name="root"/> leaves the tree or is disposed. A widget may be added again later.</summary>
    internal static void Retire(GtkWidget? root)
    {
        if (root is null || root.Handle.IsInvalid || root.Handle.IsClosed) return;
        Hold(root.Handle.DangerousGetHandle());
        Watch();
    }

    private static void Hold(nint widget)
    {
        if (Held.Add(widget)) GObject.Internal.Object.Ref(widget);
        for (var child = Gtk.Internal.Widget.GetFirstChild(widget); child != 0; child = Gtk.Internal.Widget.GetNextSibling(child)) Hold(child);
    }

    /// <summary>Releases every widget nobody else needs. A parent goes first and thereby frees its children.</summary>
    internal static void Sweep()
    {
        do
        {
            Ready.Clear();
            foreach (var widget in Held) if (IsUnused(widget)) Ready.Add(widget);
            foreach (var widget in Ready) { Held.Remove(widget); GObject.Internal.Object.Unref(widget); }
        }
        while (Ready.Count != 0 && Held.Count != 0);
    }

    // GObject keeps its count behind the type pointer. GirCore's wrapper owns one reference while it exists.
    private static bool IsUnused(nint widget)
        => Marshal.ReadInt32(widget, IntPtr.Size) == (GObject.Internal.InstanceCache.TryGetObject(widget, out _) ? 2 : 1);

    // Copies disappear with a garbage collection, so there is nothing to look at in between.
    private static void Watch() { if (Interlocked.Exchange(ref _watching, 1) == 0) _ = new Collected(); }

    private static bool SweepAfterCollection()
    {
        Volatile.Write(ref _watching, 0);
        Sweep();
        if (Held.Count != 0) Watch();
        return false;
    }

    private sealed class Collected
    {
        ~Collected()
        {
            // Queued, never run here: the UI thread owns the default context while the application lives.
            try { GLib.Functions.IdleAdd(200, SweepAfterCollection); } catch (Exception) { }
        }
    }
}
