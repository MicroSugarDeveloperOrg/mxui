using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    [LibraryImport("libgtk-3.so.0")] private static partial int gtk_widget_get_sensitive(IntPtr item);
    [LibraryImport("libgtk-3.so.0")] private static partial void gtk_menu_item_activate(IntPtr item);
    [LibraryImport("libgtk-3.so.0")] private static partial int gtk_check_menu_item_get_active(IntPtr item);
    [LibraryImport("libgtk-3.so.0")] private static partial IntPtr gtk_menu_item_get_submenu(IntPtr item);
    [LibraryImport("libgtk-3.so.0")] private static partial void gtk_dialog_response(IntPtr dialog, int response);
    [LibraryImport("libgtk-3.so.0")] private static partial IntPtr gtk_window_get_default_widget(IntPtr dialog);
    [LibraryImport("libgtk-3.so.0")] private static partial int gtk_dialog_get_response_for_widget(IntPtr dialog, IntPtr widget);
    [LibraryImport("libgtk-3.so.0")] private static partial int gtk_window_get_modal(IntPtr window);

    private static string? DialogText(IntPtr dialog, string property)
    {
        ulong* buffer = stackalloc ulong[3] { 0, 0, 0 };
        var value = Abi.g_value_init((IntPtr)buffer, (UIntPtr)(16u << 2));
        try
        {
            fixed (byte* name = Utf8.Terminated(property)) Abi.g_object_get_property(dialog, (IntPtr)name, value);
            return Utf8.Read(Abi.g_value_get_string(value));
        }
        finally { Abi.g_value_unset(value); }
    }

    private static void MenusAndDialogs()
    {
        using var window = new Window();
        using var bar = new MenuShell(true);
        gtk_container_add(window.Handle, bar.Handle);
        int activations = 0, errors = 0, before = finalized;
        using (var submenu = new MenuShell(false))
        {
            submenu.Append("_打开", true, true, null, () => activations++, _ => errors++);
            submenu.AppendSeparator();
            submenu.Append("禁用", false, false, null, null, _ => errors++);
            bar.Append("文件", false, true, submenu, null, _ => errors++);
        }
        window.ShowAll();
        var roots = (IntPtr*)Abi.gtk_container_get_children(bar.Handle);
        var children = (IntPtr*)Abi.gtk_container_get_children(gtk_menu_item_get_submenu(roots[0]));
        var last = (IntPtr*)((IntPtr*)children[1])[1];
        Check(gtk_widget_get_sensitive(last[0]) == 0 && gtk_check_menu_item_get_active(children[0]) != 0, "menu state");
        Abi.g_object_weak_ref(children[0], (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Finalized, IntPtr.Zero);
        gtk_menu_item_activate(children[0]);
        Abi.g_list_free((IntPtr)children);
        Abi.g_list_free((IntPtr)roots);
        bar.Clear();
        Check(activations == 1 && errors == 0 && finalized == before + 1, "menu activation and cleanup");

        using (var dialog = new MessageDialog(window.Handle, MessageType.Warning)
            { Title = "标题", Text = "文字 %s %d", SecondaryText = "明细 %1" })
        {
            Abi.g_object_weak_ref(dialog.Handle, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Finalized, IntPtr.Zero);
            Check(DialogText(dialog.Handle, "text") == "文字 %s %d" &&
                DialogText(dialog.Handle, "secondary-text") == "明细 %1", "literal text");
            Check(Abi.gtk_window_get_transient_for(dialog.Handle) == window.Handle &&
                gtk_window_get_modal(dialog.Handle) != 0, "modal parent");
            dialog.AddButton("确定", 17);
            dialog.AddButton("取消", 23);
            dialog.DefaultResponse = 17;
            Check(gtk_dialog_get_response_for_widget(dialog.Handle, gtk_window_get_default_widget(dialog.Handle)) == 17,
                "default response");
            MainLoop.Idle(() => { gtk_dialog_response(dialog.Handle, 23); return false; });
            Check(dialog.Run() == 23, "cancel response");
        }
        Check(finalized == before + 2, "dialog release");
        Console.WriteLine("Menu state, activation, cleanup and modal literal text, response, release OK");
    }
}
