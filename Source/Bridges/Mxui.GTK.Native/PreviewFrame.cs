using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

internal sealed class PreviewFrame : Widget
{
    internal PreviewFrame(string? caption) : base(Create(() => Abi.gtk_frame_new(IntPtr.Zero)), NativeOwnership.Transfer)
    {
        try
        {
            using var label = new Label { Text = caption ?? string.Empty };
            Abi.gtk_widget_set_margin_top(label.Handle, 10);
            Abi.gtk_widget_set_margin_bottom(label.Handle, 10);
            Abi.gtk_widget_set_margin_start(label.Handle, 10);
            Abi.gtk_widget_set_margin_end(label.Handle, 10);
            Abi.gtk_label_set_max_width_chars(label.Handle, 32);
            Abi.gtk_label_set_ellipsize(label.Handle, 3); // PANGO_ELLIPSIZE_END
            Abi.gtk_container_add(Handle, label.Handle);
        }
        catch { Dispose(); throw; }
    }
}
