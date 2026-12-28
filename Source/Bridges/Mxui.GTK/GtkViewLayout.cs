using MicroSugar.Mxui.GTK.Native.Gtk;

namespace MicroSugar.Mxui.GTK;

/// <summary>Layout entry point for optional platform extensions. Keeps the internal parent-host
/// registry private. Call on the GTK UI thread with parent-relative logical coordinates.</summary>
public static class GtkViewLayout
{
    /// <summary>Convert Core logical pixels to GTK application pixels for this widget.</summary>
    public static double GetLogicalToGtkScale(Widget view)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        return Dpi.FactorOf(view);
    }

    /// <summary>Convert GTK application pixels to physical device pixels.</summary>
    public static double GetGtkToDeviceScale(Widget view)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        return Math.Max(1, Native.Abi.gtk_widget_get_scale_factor(view.Handle));
    }

    public static void ApplyFrame(Widget view, Rect frame)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));

        var host = GtkFrameHosts.From(GtkPeers.Parent(view));
        // Fixed hosts own both the request and the move, including direct host calls.
        if (host?.RequestsChildSize != true)
        {
            var pixels = Layout.RoundFrame(frame, Dpi.FactorOf(view));
            Native.Abi.gtk_widget_set_size_request(view.Handle, pixels.Width, pixels.Height);
        }
        host?.SetChildFrame(view, frame);
    }
}

/// <summary>Layout of a native child relative to its Mxui parent on the GTK thread.</summary>
public static class NativeViewLayout
{
    /// <summary>Apply the parent-relative frame in DIPs.</summary>
    public static void SetFrame(Widget view, Rect frame) => GtkViewLayout.ApplyFrame(view, frame);

    /// <summary>GTK units per DIP at this widget.</summary>
    public static double GetScale(Widget view) => GtkViewLayout.GetLogicalToGtkScale(view);
}
