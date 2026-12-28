using MicroSugar.Mxui.Rendering;

#if MXUI_GTK4_CAIRO
namespace MicroSugar.Mxui.GTK4.Rendering;
#else
namespace MicroSugar.Mxui.GTK.Rendering;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;
#endif

internal static class GtkCairoRasterFrame
{
    internal static unsafe void Paint(Cairo.Context context, RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        int width = info.PixelWidth;
        int height = info.PixelHeight;
        if (pixels == IntPtr.Zero || rowBytes < checked(width * 4))
            throw new ArgumentException("The raster frame has invalid pixel storage.", nameof(pixels));

        // Cairo may retain the source in a recording surface after the callback.
        // Give it independent storage and swap RGBA to native-endian premultiplied ARGB.
        using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, width, height);
        if (surface.Status != Cairo.Status.Success)
            throw new InvalidOperationException($"Cairo raster frame creation failed: {surface.Status}.");

        int stride = surface.Stride;
#if MXUI_GTK4_CAIRO
        fixed (byte* data = surface.GetData())
        {
            Copy(data);
        }
#else
        Copy((byte*)surface.DataPtr);
#endif
        void Copy(byte* destination)
        {
            for (int y = 0; y < height; y++)
            {
                var source = (byte*)pixels + y * rowBytes;
                var target = (uint*)(destination + y * stride);
                for (int x = 0; x < width; x++, source += 4)
                    target[x] = (uint)(source[3] << 24 | source[0] << 16 | source[1] << 8 | source[2]);
            }
        }

        surface.MarkDirty();
        context.Save();
        try
        {
            context.NewPath();
            context.Rectangle(0, 0, width / info.ScaleX, height / info.ScaleY);
            context.Clip();
            context.Scale(1 / info.ScaleX, 1 / info.ScaleY);
            using var pattern = new Cairo.SurfacePattern(surface)
                { Filter = Cairo.Filter.Bilinear, Extend = Cairo.Extend.Pad };
            context.SetSource(pattern);
            context.Paint();
        }
        finally { context.Restore(); }
        if (context.Status != Cairo.Status.Success)
            throw new InvalidOperationException($"Cairo raster frame paint failed: {context.Status}.");
    }
}
