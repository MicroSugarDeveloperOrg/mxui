using System;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void FixedAndPreview()
    {
        using var clip = ClipFixed.Create();
        using var content = new Fixed();
        clip.SetSizeRequest(160, 90);
        content.SetSizeRequest(320, 170);
        Abi.gtk_fixed_put(clip.Handle, content.Handle, -20, -20);
        clip.ShowAll();
        Check(WidgetLayout.NaturalSize(clip.Handle) == (160, 90), "overlay clip ignores larger child");
        Abi.gtk_container_remove(clip.Handle, content.Handle);
        Console.WriteLine("GTK3 overlay clip 160x90 over 320x170 OK");

        using var canvas = new Fixed();
        using var preview = new PreviewFrame("跨窗口文本");
        var label = Abi.gtk_bin_get_child(preview.Handle);
        Check(label != IntPtr.Zero && Utf8.Read(Abi.gtk_label_get_text(label)) == "跨窗口文本", "drag preview label");
        Check(Abi.gtk_widget_get_margin_top(label) == 10, "preview inset");
        Abi.gtk_fixed_put(canvas.Handle, preview.Handle, 27, 51);
        Check(Abi.gtk_widget_get_parent(preview.Handle) == canvas.Handle, "canvas parent");
        Abi.gtk_fixed_move(canvas.Handle, preview.Handle, 74, 96);
        Abi.gtk_container_remove(canvas.Handle, preview.Handle);
        Check(Abi.gtk_widget_get_parent(preview.Handle) == IntPtr.Zero, "removed");
        using var second = new Button();
        Abi.gtk_fixed_put(canvas.Handle, preview.Handle, 0, 0);
        Abi.gtk_fixed_put(canvas.Handle, second.Handle, 40, 0);
        int visited = 0;
        ContainerChildren.Visit(canvas.Handle, child =>
        {
            visited++;
            ContainerChildren.RemoveExcept(canvas.Handle, child);
            Check(Abi.gtk_widget_get_parent(child) == canvas.Handle, "retained child");
        });
        Check(visited == 1, "detached sibling skipped");
        ContainerChildren.RemoveExcept(canvas.Handle);
        Check(Abi.gtk_widget_get_parent(second.Handle) == IntPtr.Zero &&
            Abi.gtk_widget_get_parent(preview.Handle) == IntPtr.Zero, "empty after reentrant removal");
        Console.WriteLine("Reentrant GTK container removal OK");
        Console.WriteLine("GTK fixed parent, UTF-8 preview and removal OK");
    }
}
