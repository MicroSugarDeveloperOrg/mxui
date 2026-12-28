using System;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void NativeTitleBar()
    {
        using var bar = new HeaderBar();
        using var label = new Label { Text = "自定义标题" };
        using var overlay = new Overlay();
        using var content = new Button();
        HeaderBar.SetTitle(bar.Handle, "窗口");
        Check(Utf8.Read(Abi.gtk_header_bar_get_title(bar.Handle)) == "窗口", "header UTF-8");
        HeaderBar.SetDecoration(bar.Handle, ":minimize,maximize,close");
        Check(Utf8.Read(Abi.gtk_header_bar_get_decoration_layout(bar.Handle)) == ":minimize,maximize,close", "header decoration");
        Abi.gtk_header_bar_set_custom_title(bar.Handle, label.Handle);
        Check(Abi.gtk_header_bar_get_custom_title(bar.Handle) == label.Handle, "custom title");
        overlay.Add(content.Handle);
        overlay.AddOverlay(bar.Handle);
        overlay.RemoveIfParent(label.Handle);
        Check(Abi.gtk_widget_get_parent(bar.Handle) == overlay.Handle &&
              Abi.gtk_widget_get_parent(label.Handle) == bar.Handle, "overlay parents");
        overlay.RemoveIfParent(bar.Handle);
        overlay.RemoveIfParent(content.Handle);
        Abi.gtk_header_bar_set_custom_title(bar.Handle, IntPtr.Zero);
        Check(Abi.gtk_widget_get_parent(bar.Handle) == IntPtr.Zero &&
              Abi.gtk_widget_get_parent(label.Handle) == IntPtr.Zero &&
              Abi.gtk_widget_get_parent(content.Handle) == IntPtr.Zero, "detach title and overlay");
        Console.WriteLine("HeaderBar title, decoration, overlay and detach OK");
    }
}
