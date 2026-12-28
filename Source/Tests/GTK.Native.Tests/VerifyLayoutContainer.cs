using System;
using System.Collections.Generic;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void VerifyLayoutContainer()
    {
        using var panel = Widget.FromHandle(LayoutContainer.Create(), NativeOwnership.Transfer);
        using var a = new Button();
        using var b = new Label();
        var state = LayoutContainer.For(panel.Handle);
        Abi.gtk_container_add(panel.Handle, a.Handle);
        Abi.gtk_container_add(panel.Handle, b.Handle);
        state.Move(b.Handle, 0);
        var visited = new List<IntPtr>();
        ContainerChildren.Visit(panel.Handle, visited.Add);
        Check(visited.Count == 2 && visited[0] == b.Handle && visited[1] == a.Handle, "Layout forall order");
        Abi.gtk_container_remove(panel.Handle, b.Handle);
        Check(Abi.gtk_widget_get_parent(b.Handle) == IntPtr.Zero && state.Children.Count == 1, "Layout remove");
        Abi.gtk_widget_destroy(panel.Handle);
        Check(state.Children.Count == 0, "Layout native teardown");
    }
}
