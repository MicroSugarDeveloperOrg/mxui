using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>A host's platform view is an Overlay so native overlay slots can stack above
/// the surface (c6ede7ed). Input, ATK and pixels belong to the drawing widget inside it.</summary>
internal static class GtkHostWidgets
{
    public static Gtk.Widget DrawingWidget(IRenderSurfaceHost host)
        => Find((Gtk.Widget)host.PlatformView.View!) ?? throw new InvalidOperationException("Missing drawing area.");

    private static Gtk.Widget? Find(Gtk.Widget widget)
    {
        if (A3.g_type_check_instance_is_a(widget.Handle, A3.gtk_drawing_area_get_type()) != 0 || A3.g_type_check_instance_is_a(widget.Handle, A3.gtk_gl_area_get_type()) != 0) return widget;
        if (A3.g_type_check_instance_is_a(widget.Handle, A3.gtk_container_get_type()) != 0)
            foreach (var child in widget.Children)
                if (Find(child) is { } found) return found;
        return null;
    }
}
