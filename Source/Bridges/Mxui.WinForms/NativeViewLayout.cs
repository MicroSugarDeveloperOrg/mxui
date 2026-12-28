using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

/// <summary>Lays out a WinForms control inside Mxui. For handlers that wrap a control of an application or a library.</summary>
public static class NativeViewLayout
{
    /// <summary>Places the control inside its Mxui parent. The frame is in device-independent pixels.</summary>
    public static void SetFrame(Control view, Rect frame)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        var location = new System.Drawing.Point(Dpi.ToDevice(view, frame.X), Dpi.ToDevice(view, frame.Y));
        var size = new System.Drawing.Size(Dpi.ToDevice(view, frame.Width), Dpi.ToDevice(view, frame.Height));
        if (view.Location != location) view.Location = location;
        if (view.Size != size) view.Size = size;
    }

    /// <summary>Pixels for one device-independent pixel on the display of the control's window.</summary>
    public static double GetScale(Control view) => Dpi.Scale(view ?? throw new ArgumentNullException(nameof(view)));
}
