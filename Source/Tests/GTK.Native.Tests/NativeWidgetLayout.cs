using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void NativeWidgetLayout()
    {
        using var widget = new Button();
        var handle = widget.Handle;
        WidgetLayout.AlignStart(handle);
        WidgetLayout.Width(handle, 175);
        WidgetLayout.Height(handle, 63);
        WidgetLayout.Width(handle, 182);
        Check(WidgetLayout.Request(handle) == (182, 63), "preserve secondary request");
        WidgetLayout.SetVisible(handle, true);
        var natural = WidgetLayout.NaturalSize(handle);
        Check(natural.Width >= 182 && natural.Height >= 63, "natural requisition");
        WidgetLayout.SetVisible(handle, false);
        widget.ShowAll();
        Check(Abi.gtk_widget_get_visible(handle) == 0, "no-show-all");
        WidgetLayout.SetVisible(handle, true);
        Check(Abi.gtk_widget_get_visible(handle) != 0, "visibility restored");
        Check(widget.IsVisible && !widget.IsMapped && widget.Capture() is null, "unmapped capture");
        using var window = new Window();
        using var canvas = new Fixed();
        window.Add(canvas);
        Abi.gtk_fixed_put(canvas.Handle, widget.Handle, 11, 13);
        window.ShowAll();
        Check(widget.IsRealized && widget.IsMapped, "mapped widget");
        Check(widget.TryTranslateCoordinates(window, 1, 2, out var x, out var y) && x == 12 && y == 15, "widget coordinates");
        var image = window.Capture() ?? throw new System.InvalidOperationException("Missing capture");
        Check(image.PixelWidth == window.AllocatedWidth * window.ScaleFactor &&
              image.PixelHeight == window.AllocatedHeight * window.ScaleFactor, "physical pixels");
        var bytes = image.CopyRgba32Pixels();
        Check(bytes.Length == image.PixelWidth * image.PixelHeight * 4 && System.Array.Exists(bytes, b => b != 0), "visible ink");
        bytes[0] ^= 255;
        Check(image.CopyRgba32Pixels()[0] != bytes[0], "independent pixel copy");
        System.Console.WriteLine($"GTK capture {image.PixelWidth}x{image.PixelHeight} scale={window.ScaleFactor} OK");
        System.Console.WriteLine("GTK size requests, requisition and visibility OK");
    }
}
