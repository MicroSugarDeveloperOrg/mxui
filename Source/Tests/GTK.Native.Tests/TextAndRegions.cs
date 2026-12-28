using System;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.GTK.Native.Cairo;

internal static unsafe partial class Program
{
    private static void TextAndRegions()
    {
        using var label = Widget.FromHandle(gtk_label_new(IntPtr.Zero), NativeOwnership.Transfer);
        using var settings = new Settings();
        using var layout = new PangoLayout(label.Handle);
        layout.SetFont(settings.FontName ?? "Sans 10", "Sans", 16 * 1024, 400, false);
        layout.SetText("中文 abc אבג 123", true, true);
        layout.Width = -1;
        layout.GetPixelSize(out var width, out var height);
        Check(width > 0 && height > 0 && layout.FirstLineHeight() > 0, "Pango metrics");
        layout.Width = width * 512;
        layout.GetPixelSize(out var wrapped, out var lines);
        Check(wrapped < width && lines > height, "RTL wrapping");
        layout.Height = -1;
        layout.EllipsizeEnd();
        layout.GetPixelSize(out _, out var trimmed);
        Check(trimmed == height, "one-line ellipsis");

        using var region = new Region();
        using var part = new Region(new[] { new RectangleInt { Width = 5, Height = 8 } });
        region.Union(part);
        using var copy = region.Copy();
        region.Dispose();
        Check(copy.NumRectangles == 1, "independent Cairo region");
        Console.WriteLine("Pango and Cairo regions OK");
    }
}
