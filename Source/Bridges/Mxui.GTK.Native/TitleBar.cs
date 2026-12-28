using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

internal sealed unsafe class HeaderBar : Widget
{
    internal HeaderBar() : base(Create(Abi.gtk_header_bar_new), NativeOwnership.Transfer) { }

    internal static void SetTitle(IntPtr bar, string? title)
    {
        fixed (byte* value = title is null ? null : Utf8.Terminated(title))
            Abi.gtk_header_bar_set_title(bar, (IntPtr)value);
    }

    internal static void SetDecoration(IntPtr bar, string layout)
    {
        if (Utf8.Read(Abi.gtk_header_bar_get_decoration_layout(bar)) == layout) return;
        fixed (byte* value = Utf8.Terminated(layout))
            Abi.gtk_header_bar_set_decoration_layout(bar, (IntPtr)value);
    }
}

internal sealed class Overlay : Widget
{
    internal Overlay() : base(Create(Abi.gtk_overlay_new), NativeOwnership.Transfer) { }

    internal void Add(IntPtr child) => Abi.gtk_container_add(Handle, child);
    internal void AddOverlay(IntPtr child) => Abi.gtk_overlay_add_overlay(Handle, child);
    internal void RemoveIfParent(IntPtr child)
    {
        if (Abi.gtk_widget_get_parent(child) == Handle) Abi.gtk_container_remove(Handle, child);
    }
}
