using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

/// <summary>GtkMessageType values from gtk/gtkenums.h.</summary>
public enum MessageType { Info, Warning, Question, Error, Other }

internal sealed unsafe class MessageDialog : Widget
{
    // Avoid the printf-style gtk_message_dialog_new varargs ABI entirely. The
    // toplevel list owns the initial reference just as it does for GtkWindow.
    internal MessageDialog(IntPtr parent, MessageType type)
        : base(Create(() => Abi.g_object_new_with_properties(Abi.gtk_message_dialog_get_type(),
            0, IntPtr.Zero, IntPtr.Zero)), NativeOwnership.Borrowed)
    {
        try
        {
            Set("message-type", Abi.gtk_message_type_get_type(), p => Abi.g_value_set_enum(p, (int)type));
            if (parent != IntPtr.Zero) Abi.gtk_window_set_transient_for(Handle, parent);
            Abi.gtk_window_set_modal(Handle, 1);
            Abi.gtk_window_set_destroy_with_parent(Handle, 1);
        }
        catch { Dispose(); throw; }
    }

    private void Set(string name, UIntPtr type, Action<IntPtr> write)
    {
        ulong* storage = stackalloc ulong[3] { 0, 0, 0 };
        var value = Abi.g_value_init((IntPtr)storage, type);
        try
        {
            write(value);
            fixed (byte* key = Utf8.Terminated(name)) Abi.g_object_set_property(Handle, (IntPtr)key, value);
        }
        finally { Abi.g_value_unset(value); }
    }

    private void SetText(string name, string? text) => Set(name, (UIntPtr)(16u << 2), p =>
    {
        fixed (byte* s = text == null ? null : Utf8.Terminated(text)) Abi.g_value_set_string(p, (IntPtr)s);
    });

    internal string? Title
    {
        set
        {
            fixed (byte* p = value == null ? null : Utf8.Terminated(value)) Abi.gtk_window_set_title(Handle, (IntPtr)p);
        }
    }
    internal string Text { set => SetText("text", value); }
    internal string? SecondaryText { set => SetText("secondary-text", value); }

    internal void AddButton(string text, int response)
    {
        fixed (byte* p = Utf8.Terminated(text)) Abi.gtk_dialog_add_button(Handle, (IntPtr)p, response);
    }
    internal int DefaultResponse { set => Abi.gtk_dialog_set_default_response(Handle, value); }
    internal int Run() => Abi.gtk_dialog_run(Handle);
    internal override void BeforeRelease(IntPtr owned) => Abi.gtk_widget_destroy(owned);
}
