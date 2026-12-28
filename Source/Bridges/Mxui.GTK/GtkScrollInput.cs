using MicroSugar.Mxui.GTK.Native.Gdk;

namespace MicroSugar.Mxui.GTK;

/// <summary>GTK wheel steps, including smooth Linux events, in the framework's wheel convention.</summary>
public static class GtkScrollInput
{
    public static (double X, double Y) GetDelta(Native.Gdk.EventScroll input)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        return Normalize((ScrollDirection)input.Direction, input.DeltaX, input.DeltaY, input.IsTouchpad);
    }
    internal static (double X, double Y) Normalize(ScrollDirection direction, double x, double y, bool touchpad = false)
        => direction switch
        {
            ScrollDirection.Up => (0, 120), ScrollDirection.Down => (0, -120),
            ScrollDirection.Left => (120, 0), ScrollDirection.Right => (-120, 0),
            ScrollDirection.Smooth when touchpad => (-x * 10, -y * 10),
            ScrollDirection.Smooth => (-x * 120, -y * 120), _ => (0, 0)
        };
}
