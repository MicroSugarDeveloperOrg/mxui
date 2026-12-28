using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

internal sealed unsafe class MenuShell : Widget
{
    internal MenuShell(bool bar) : base(Create(bar ? Abi.gtk_menu_bar_new : Abi.gtk_menu_new),
        NativeOwnership.Transfer) { }

    internal bool Visible => Abi.gtk_widget_get_visible(Handle) != 0;

    internal void Clear()
    {
        // gtk_container_get_children transfers only the list. Keep the widget alive across remove.
        var list = Abi.gtk_container_get_children(Handle);
        try
        {
            for (var link = (IntPtr*)list; link != null; link = (IntPtr*)link[1])
            {
                using var child = FromHandle(link[0], NativeOwnership.Borrowed);
                Abi.gtk_container_remove(Handle, child.Handle);
                Abi.gtk_widget_destroy(child.Handle);
            }
        }
        finally { Abi.g_list_free(list); }
    }

    internal void AppendSeparator()
    {
        using var item = FromHandle(Abi.gtk_separator_menu_item_new(), NativeOwnership.Transfer);
        Abi.gtk_menu_shell_append(Handle, item.Handle);
    }

    internal void Append(string label, bool check, bool enabled, MenuShell? submenu,
        Action? activate, Action<Exception> report)
    {
        IntPtr item;
        fixed (byte* p = Utf8.Terminated(label))
            item = check ? Abi.gtk_check_menu_item_new_with_mnemonic((IntPtr)p)
                         : Abi.gtk_menu_item_new_with_mnemonic((IntPtr)p);
        using var lease = FromHandle(item, NativeOwnership.Transfer);
        if (check) Abi.gtk_check_menu_item_set_active(item, 1);
        Abi.gtk_widget_set_sensitive(item, enabled ? 1 : 0);
        if (submenu != null) Abi.gtk_menu_item_set_submenu(item, submenu.Handle);
        else if (activate != null) lease.Connect("activate", activate, report);
        Abi.gtk_menu_shell_append(Handle, item);
    }
}
