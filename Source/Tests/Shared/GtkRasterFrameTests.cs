using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;
#if MXUI_TEST_GTK4
using DrawingSession = MicroSugar.Mxui.GTK4.Rendering.Gtk4DrawingSession;
#else
using DrawingSession = MicroSugar.Mxui.GTK.Rendering.GtkDrawingSession;
#endif

namespace MicroSugar.Mxui.ContractTests;
#if !MXUI_TEST_GTK4

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;
#endif

[TestClass]
public class GtkRasterFrameTests
{
#if MXUI_TEST_GTK4
    [ClassInitialize]
    public static void Initialize(TestContext _) => Cairo.Module.Initialize();
#endif

    [TestMethod, DoNotParallelize, TestCategory("GtkDisplay")]
    public void UnmappedViewportAndRasterFrameCapabilities()
    {
#if MXUI_TEST_GTK4
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("Requires GTK4 display.");
        using var area = Gtk.GLArea.New();
        GTK4.Gtk4GlContext.Configure(area);
        Assert.IsNull(GTK4.Gtk4GlContext.GetError(area));
        using var host = new GTK4.Rendering.Gtk4RenderSurfaceHost();
#else
        Gtk.Application.Init();
        using var area = new GTK.GtkGlViewport(false, true, () => {}, () => {}, () => {}, () => {}, () => {}, (_,_,_) => {});
        Assert.IsFalse(area.IsMapped);
        Assert.IsFalse(area.IsRealized);
        using var host = new GTK.Rendering.GtkRenderSurfaceHost();
#endif
        var frames = (IRenderSurfaceRasterFrameFeature)host;
        Assert.AreEqual(RasterFrameChannelOrder.Rgba32, frames.ChannelOrder);
        Assert.IsTrue(typeof(IPixelEffectLayerDrawingContext).IsAssignableFrom(typeof(DrawingSession)));
    }

    [TestMethod]
    [DataRow(1.0)]
    [DataRow(1.25)]
    public void PaintKeepsPremultipliedPixelsAndSeparatedDamageAtNativePixelPitch(double scale)
    {
        const int width = 12, height = 5, rowBytes = width * 4 + 8;
        var pixels = new byte[rowBytes * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var offset = y * rowBytes + x * 4;
                pixels[offset + (x == 7 ? 2 : 0)] = 128;
                pixels[offset + 3] = 128;
            }
        }

        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, width, height);
        using var context = new Cairo.Context(target);
        context.Scale(scale, scale);
        context.Rectangle(0, 0, 3 / scale, height / scale);
        context.Rectangle(6 / scale, 0, 6 / scale, height / scale);
        context.Clip();
        var info = new RenderSurfaceInfo(new Size(9 / scale, height / scale), width, height, scale, 1);
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            using var session = new DrawingSession(context, info, () => { });
            session.DrawRasterFrame(info, pin.AddrOfPinnedObject(), rowBytes);
        }
        finally { pin.Free(); }

        target.Flush();
        Assert.AreEqual(0x80800000u, Pixel(target, 1, 2), "Preserve premultiplied red.");
        Assert.AreEqual(0u, Pixel(target, 4, 2), "Keep the gap between native damage rectangles.");
        Assert.AreEqual(0x80000080u, Pixel(target, 7, 2), "The blue pixel stays aligned at fractional scale.");
        Assert.AreEqual(0u, Pixel(target, 10, 2), "Clip backing pixels outside the logical surface.");
    }

#if MXUI_TEST_GTK4
    [TestMethod]
    public void DeferredCairoReplayDoesNotReadTheBorrowedBuffer()
    {
        if (!OperatingSystem.IsLinux()) Assert.Inconclusive("This recording-surface probe uses the Linux Cairo ABI.");
        IntPtr recording = cairo_recording_surface_create(0x3000, IntPtr.Zero); // CAIRO_CONTENT_COLOR_ALPHA
        IntPtr recordingContext = cairo_create(recording);
        try
        {
            var info = new RenderSurfaceInfo(new Size(1, 1), 1, 1, 1, 1);
            using (var context = new Cairo.Context(Cairo.Internal.ContextOwnedHandle.FromUnowned(recordingContext)))
            using (var session = new DrawingSession(context, info, () => { }))
            {
                var pixels = new byte[] { 64, 0, 0, 128 };
                var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                try
                {
                    session.DrawRasterFrame(info, pin.AddrOfPinnedObject(), 4);
                    Array.Clear(pixels);
                }
                finally { pin.Free(); }
            }

            using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 1, 1);
            using var replay = new Cairo.Context(target);
            cairo_set_source_surface(replay.Handle.DangerousGetHandle(), recording, 0, 0);
            replay.Paint();
            target.Flush();
            Assert.AreEqual(0x80400000u, Pixel(target, 0, 0));
        }
        finally
        {
            cairo_destroy(recordingContext);
            cairo_surface_destroy(recording);
        }
    }

    [DllImport("libcairo.so.2")]
    private static extern IntPtr cairo_recording_surface_create(int content, IntPtr extents);

    [DllImport("libcairo.so.2")]
    private static extern IntPtr cairo_create(IntPtr surface);

    [DllImport("libcairo.so.2")]
    private static extern void cairo_destroy(IntPtr context);

    [DllImport("libcairo.so.2")]
    private static extern void cairo_set_source_surface(IntPtr context, IntPtr surface, double x, double y);

    [DllImport("libcairo.so.2")]
    private static extern void cairo_surface_destroy(IntPtr surface);
#endif

    private static uint Pixel(Cairo.ImageSurface surface, int x, int y)
    {
        int offset = y * surface.Stride + x * 4;
#if MXUI_TEST_GTK4
        return BitConverter.ToUInt32(surface.GetData().Slice(offset, 4));
#else
        return unchecked((uint)Marshal.ReadInt32(surface.DataPtr, offset));
#endif
    }
}
