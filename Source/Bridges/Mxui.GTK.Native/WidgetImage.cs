using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

/// <summary>Immutable widget pixels independent of the GTK widget and its lifetime.</summary>
public sealed class WidgetImage
{
    private readonly byte[] pixels;

    internal unsafe WidgetImage(Cairo.Drawing.ImageSurface surface)
    {
        PixelWidth = surface.Width;
        PixelHeight = surface.Height;
        pixels = new byte[checked(PixelWidth * PixelHeight * 4)];
        surface.Flush();
        var data = (byte*)surface.DataPtr;
        var stride = surface.Stride;
        var offset = 0;
        for (int y = 0; y < PixelHeight; y++)
        {
            // CAIRO_FORMAT_ARGB32 stores native-endian premultiplied words.
            var row = (uint*)(data + y * stride);
            for (int x = 0; x < PixelWidth; x++)
            {
                var argb = row[x];
                var alpha = (byte)(argb >> 24);
                pixels[offset++] = Straight((byte)(argb >> 16), alpha);
                pixels[offset++] = Straight((byte)(argb >> 8), alpha);
                pixels[offset++] = Straight((byte)argb, alpha);
                pixels[offset++] = alpha;
            }
        }

        static byte Straight(byte value, byte alpha) => alpha == 0 ? (byte)0 :
            (byte)Math.Min(255, (value * 255 + alpha / 2) / alpha);
    }

    public int PixelWidth { get; }
    public int PixelHeight { get; }
    /// <summary>Returns a new copy of the straight-alpha RGBA8 pixels, top row first.</summary>
    public byte[] CopyRgba32Pixels() => (byte[])pixels.Clone();
}
