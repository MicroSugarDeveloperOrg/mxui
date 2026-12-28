using Gtk;

namespace MicroSugar.Mxui.GTK4;

/// <summary>Parent-relative logical frame entry point for optional GTK4 extensions.
/// The parent-host registry remains internal. Call only on the GTK UI thread.</summary>
public static class GtkViewLayout
{
    /// <summary>Core DIP 到 GTK widget 单位的比例，供同平台渲染扩展使用。</summary>
    public static double GetLogicalToGtkScale(Widget view)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        return Dpi.FactorOf(view);
    }

    /// <summary>GTK widget 单位到设备像素的比例；优先使用可表示分数值的 GDK surface。</summary>
    public static double GetGtkToDeviceScale(Widget view)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        return Dpi.GtkScaleOf(view);
    }

    public static void ApplyFrame(Widget view, Rect frame)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        view.SetSizeRequest(Dpi.ToGtkSize(frame.Width, view, minimum: 0),
            Dpi.ToGtkSize(frame.Height, view, minimum: 0));
        GtkFrameHosts.From(view.GetParent())?.SetChildFrame(view, frame);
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
