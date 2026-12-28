using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe class ContainerChildren
{
    // A remove or a sensitivity change can synchronously detach a later sibling.
    // Keep the whole transfer-container snapshot valid until the visit completes.
    internal static void Visit(IntPtr container, Action<IntPtr> visit)
    {
        var list = Abi.gtk_container_get_children(container);
        for (var link = (IntPtr*)list; link != null; link = (IntPtr*)link[1])
            Abi.g_object_ref(link[0]);
        try
        {
            for (var link = (IntPtr*)list; link != null; link = (IntPtr*)link[1])
                if (Abi.gtk_widget_get_parent(link[0]) == container) visit(link[0]);
        }
        finally
        {
            for (var link = (IntPtr*)list; link != null; link = (IntPtr*)link[1])
                Abi.g_object_unref(link[0]);
            Abi.g_list_free(list);
        }
    }

    internal static void RemoveExcept(IntPtr container, IntPtr keep = default) =>
        Visit(container, child => { if (child != keep) Abi.gtk_container_remove(container, child); });
}
