using System.Runtime.InteropServices;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.OpenGL;
using MicroSugar.Mxui.Typography;
#if MXUI_TEST_GTK4
using CairoSnapshot = MicroSugar.Mxui.GTK4.Rendering.Gtk4DrawingSnapshotBackend;
using GpuHost = MicroSugar.Mxui.GTK4.Rendering.OpenGL.GtkOpenGlRenderSurfaceHost;
using NativeLayout = MicroSugar.Mxui.GTK4.Rendering.Gtk4TextLayout;
#else
using CairoSnapshot = MicroSugar.Mxui.GTK.Rendering.GtkDrawingSnapshotBackend;
using GpuHost = MicroSugar.Mxui.GTK.Rendering.OpenGL.GtkOpenGlRenderSurfaceHost;
using NativeLayout = MicroSugar.Mxui.GTK.Rendering.GtkTextLayout;
#endif

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    private const string MixedColorGlyphText = "ABC    😀 👩‍💻";
    private const int EmojiStart = 7;
    private static readonly Color GlyphRed = Color.FromRgb(210, 28, 41);
    private static readonly Color GlyphBlue = Color.FromRgb(27, 63, 213);

    [TestMethod, DataRow(16, 1), DataRow(32, 2)]
    public void CairoColorGlyphsPreservePaletteAndRecolorOrdinaryInk(int size, int scale)
    {
        if (!OperatingSystem.IsLinux()) Assert.Inconclusive("This fixture uses the Linux Pango font fallback.");
        var info = new RenderSurfaceInfo(new Size(300, 140), 300 * scale, 140 * scale, scale, 1);
        var frame = CaptureCairoColorGlyphs(info, size);
        AssertColorGlyphPixels(frame);
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void HotGlyphSurvivesStreamingImages()
    {
        if (!OperatingSystem.IsLinux()) Assert.Inconclusive("This fixture reads Linux OpenGL pixels.");
        InitializeToolkit();
        Func<long>? textUploads = null;
        using var host = new GpuHost(budget =>
        {
#if MXUI_TEST_GTK4
            // GTK4 chooses desktop GL or OpenGL ES; the backend has to match the context it created.
            if (IsOpenGlesContext())
            {
                var gles = new MicroSugar.Mxui.Rendering.OpenGLES.OpenGlDrawingBackend(maximumTextureBytes: 1500000);
                textUploads = () => gles.TextUploads;
                return gles;
            }
#endif
            var desktop = new OpenGlDrawingBackend(maximumTextureBytes: 1500000);
            textUploads = () => desktop.TextUploads;
            return desktop;
        });
#if MXUI_TEST_GTK4
        using var window = Gtk.Window.New();
#else
        using var window = new Gtk.Window();
#endif
        var widget = (Gtk.Widget)host.PlatformView.View!;
        window.SetDefaultSize(300, 140);
#if MXUI_TEST_GTK4
        window.SetChild(widget);
#else
        window.Add(widget);
#endif
        GlyphPixels? pixels = null;
        long uploads = 0;
        var data = new byte[512 * 512 * 4];
        Array.Fill(data, (byte)255);
        TextLayout? layout = null;
        long bytes = 0, ticks = 0;
        int i = 0;
        EventHandler frame = (_, _) =>
        {
            if (pixels is not null) return;
            var info = host.Info;
            var image = DrawingImage.FromRgba32(512, 512, data);
            var start = GC.GetAllocatedBytesForCurrentThread();
            var time = System.Diagnostics.Stopwatch.GetTimestamp();
            using (var session = host.BeginGpuDraw(info, new RenderFrame(i + 1, TimeSpan.Zero, TimeSpan.Zero)))
            {
                ((IImageSamplingDrawingContext)session.Context).DrawImage(image, new(0, 0, 512, 512), new(100, 0, 40, 40), ImageSampling.Nearest);
                var context = (ITextLayoutContext)session.Context;
                layout ??= context.CreateTextLayout(new TextLayoutRequest("ABC", new FontDescriptor(fontSize: 16)));
                context.DrawTextLayout(layout, new Point(10, 8), GlyphRed);
            }
            if (++i == 10) uploads = textUploads!();
            if (i > 10)
            {
                ticks += System.Diagnostics.Stopwatch.GetTimestamp() - time;
                bytes += GC.GetAllocatedBytesForCurrentThread() - start;
            }
            Assert.IsTrue(host.TextureBytes <= 1500000);
            if (i < 40) return;
            uploads = textUploads!() - uploads;
            layout?.Dispose();
            pixels = new GlyphPixels(info, default, ReadGlGlyphPixels(info), true);
            TestContext.WriteLine($"submit {ticks * 1000d / System.Diagnostics.Stopwatch.Frequency / 30} ms {bytes / 30} B uploads={uploads}");
        };
        host.Frame += frame;
        try
        {
            ShowWindow(window);
            host.SetFrame(new Rect(0, 0, 300, 140));
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (pixels is null && host.LastError is null && wait.Elapsed.TotalSeconds < 8)
            {
                if (host.IsAvailable && host.IsVisible) host.RequestFrame();
                Pump();
                Thread.Sleep(5);
            }
            if (host.LastError is NotSupportedException unavailable && unavailable.Message.StartsWith("Hardware OpenGL 2D is unavailable:", StringComparison.Ordinal))
                Assert.Inconclusive(unavailable.Message);
            Assert.IsNull(host.LastError, host.LastError?.ToString());
            Assert.IsNotNull(pixels, "The GLArea never produced a color glyph frame.");
            Assert.IsTrue(pixels.Count(new(10, 8, 60, 32), p => p.R > 140 && p.G < 60) > 5);
            Assert.IsTrue(pixels.Count(new(110, 10, 10, 10), p => p.R == 255 && p.G == 255 && p.B == 255) > 0);
            Assert.AreEqual(0L, uploads);
        }
        finally
        {
            host.Frame -= frame;
            HideWindow(window);
#if MXUI_TEST_GTK4
            window.SetChild(null);
#else
            window.Remove(widget);
#endif
            host.Dispose();
            window.Destroy();
        }
    }

    [TestMethod, DataRow(16), DataRow(32), TestCategory("GtkDisplay")]
    public void OpenGlColorGlyphsPreservePaletteAndShareOrdinaryMasks(int size)
    {
        if (!OperatingSystem.IsLinux()) Assert.Inconclusive("This fixture reads Linux OpenGL pixels.");
        InitializeToolkit();
        CaptureCairoColorGlyphs(new RenderSurfaceInfo(new Size(300, 140), 300, 140, 1, 1), size);
        Func<long>? textUploads = null;
        using var host = new GpuHost(budget =>
        {
#if MXUI_TEST_GTK4
            // GTK4 chooses desktop GL or OpenGL ES; the backend has to match the context it created.
            if (IsOpenGlesContext())
            {
                var gles = new MicroSugar.Mxui.Rendering.OpenGLES.OpenGlDrawingBackend(maximumTextureBytes: budget);
                textUploads = () => gles.TextUploads;
                return gles;
            }
#endif
            var desktop = new OpenGlDrawingBackend(maximumTextureBytes: budget);
            textUploads = () => desktop.TextUploads;
            return desktop;
        });
#if MXUI_TEST_GTK4
        using var window = Gtk.Window.New();
#else
        using var window = new Gtk.Window();
#endif
        var widget = (Gtk.Widget)host.PlatformView.View!;
        window.SetDefaultSize(300, 140);
#if MXUI_TEST_GTK4
        window.SetChild(widget);
#else
        window.Add(widget);
#endif
        GlyphPixels? pixels = null;
        long uploads = 0;
        EventHandler frame = (_, _) =>
        {
            if (pixels is not null) return;
            var info = host.Info;
            var before = textUploads!();
            ColorGlyphBounds bounds;
            using (var session = host.BeginGpuDraw(info, new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero)))
                bounds = DrawColorGlyphSamples((ITextLayoutContext)session.Context, size);
            uploads = textUploads() - before;
            pixels = new GlyphPixels(info, bounds, ReadGlGlyphPixels(info), bottomUp: true);
        };
        host.Frame += frame;
        try
        {
            ShowWindow(window);
            host.SetFrame(new Rect(0, 0, 300, 140));
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (pixels is null && host.LastError is null && wait.Elapsed.TotalSeconds < 8)
            {
                if (host.IsAvailable && host.IsVisible) host.RequestFrame();
                Pump();
                Thread.Sleep(5);
            }
            if (host.LastError is NotSupportedException unavailable && unavailable.Message.StartsWith("Hardware OpenGL 2D is unavailable:", StringComparison.Ordinal))
                Assert.Inconclusive(unavailable.Message);
            Assert.IsNull(host.LastError, host.LastError?.ToString());
            Assert.IsNotNull(pixels, "The GLArea never produced a color glyph frame.");
            AssertColorGlyphPixels(pixels);
            Assert.AreEqual(3L, uploads, "Two foregrounds need two mixed-color tiles but share one ordinary alpha mask.");
            TestContext.WriteLine($"{host.Renderer}, {size} DIP, {host.Info.ScaleX}×, glyph uploads={uploads}");
        }
        finally
        {
            host.Frame -= frame;
            HideWindow(window);
#if MXUI_TEST_GTK4
            window.SetChild(null);
#else
            window.Remove(widget);
#endif
            host.Dispose();
            window.Destroy();
        }
    }

    private static GlyphPixels CaptureCairoColorGlyphs(RenderSurfaceInfo info, int size)
    {
        ColorGlyphBounds bounds = default;
        var image = new CairoSnapshot().Capture(info, context =>
            bounds = DrawColorGlyphSamples((ITextLayoutContext)context, size));
        var pixels = new GlyphPixels(info, bounds, image.CopyRgba32Pixels(), bottomUp: false);
        if (!bounds.HasColor && pixels.Count(bounds.Emoji, IsYellowGlyph) == 0)
            Assert.Inconclusive("Pango/Cairo did not find a color font for the emoji fixture.");
        return pixels;
    }

    private static ColorGlyphBounds DrawColorGlyphSamples(ITextLayoutContext context, int size)
    {
        var style = new FontDescriptor(fontSize: size);
        using var mixed = context.CreateTextLayout(new TextLayoutRequest(MixedColorGlyphText, style));
        using var plain = context.CreateTextLayout(new TextLayoutRequest("ABC", style));
        var geometry = (ITextRangeGeometryContext)context;
        var ink = geometry.GetTextRangeBounds(mixed, 0, 3).Single();
        var emoji = geometry.GetTextRangeBounds(mixed, EmojiStart, 2).Single();
        context.DrawTextLayout(mixed, new Point(10, 8), GlyphRed);
        context.DrawTextLayout(mixed, new Point(10, 68), GlyphBlue);
        context.DrawTextLayout(plain, new Point(210, 8), GlyphRed);
        context.DrawTextLayout(plain, new Point(210, 68), GlyphBlue);
        return new(Translate(ink, 10, 8), Translate(emoji, 10, 8), Translate(ink, 210, 8),
            ((NativeLayout)mixed).HasColorGlyphs(), ((NativeLayout)plain).HasColorGlyphs());
    }

    private void AssertColorGlyphPixels(GlyphPixels pixels)
    {
        var redEmoji = pixels.Count(pixels.Bounds.Emoji, IsYellowGlyph);
        var secondEmoji = Translate(pixels.Bounds.Emoji, 0, 60);
        var blueEmoji = pixels.Count(secondEmoji, IsYellowGlyph);
        Assert.IsTrue(redEmoji > 10 && blueEmoji > 10, "The emoji must retain palette RGB under both foreground colors.");
        Assert.IsTrue(pixels.Bounds.HasColor, "Pango shaped a visible color run.");
        Assert.IsFalse(pixels.Bounds.PlainHasColor, "Ordinary text keeps the alpha mask route.");
        CollectionAssert.AreEqual(pixels.Slice(pixels.Bounds.Emoji), pixels.Slice(secondEmoji), "Changing foreground must not recolor the emoji.");
        foreach (var region in new[] { pixels.Bounds.MixedInk, pixels.Bounds.PlainInk })
        {
            Assert.IsTrue(pixels.Count(region, c => c.A > 100 && c.R > c.B + 25) > 8);
            Assert.IsTrue(pixels.Count(Translate(region, 0, 60), c => c.A > 100 && c.B > c.R + 25) > 8);
        }
        TestContext.WriteLine($"RGBA color samples in emoji crop={redEmoji}/{blueEmoji}, backing={pixels.Info.PixelWidth}x{pixels.Info.PixelHeight}");
    }

    private static Rect Translate(Rect value, double x, double y) => new(value.X + x, value.Y + y, value.Width, value.Height);
    private static bool IsYellowGlyph(Rgba c) => c.A > 150 && c.R > 140 && c.G > 65 && c.G > c.B + 35;

    private static byte[] ReadGlGlyphPixels(RenderSurfaceInfo info)
    {
        const uint readFramebuffer = 0x8ca8;
        GlGetInteger(0x8caa, out var previous);
        GlGetInteger(0x8ca6, out var drawing);
        var data = new byte[checked(info.PixelWidth * info.PixelHeight * 4)];
        GlBindFramebuffer(readFramebuffer, (uint)drawing);
        try { GlReadPixels(0, 0, info.PixelWidth, info.PixelHeight, 0x1908, 0x1401, data); }
        finally { GlBindFramebuffer(readFramebuffer, (uint)previous); }
        return data;
    }

#if MXUI_TEST_GTK4
    private static bool IsOpenGlesContext()
        => Marshal.PtrToStringUTF8(GlGetString(0x1f02))?.StartsWith("OpenGL ES", StringComparison.Ordinal) == true;
    [DllImport("libGL.so.1", EntryPoint = "glGetString")]
    private static extern nint GlGetString(uint name);
#endif
    [DllImport("libGL.so.1", EntryPoint = "glGetIntegerv")]
    private static extern void GlGetInteger(uint parameter, out int value);
    [DllImport("libGL.so.1", EntryPoint = "glBindFramebuffer")]
    private static extern void GlBindFramebuffer(uint target, uint framebuffer);
    [DllImport("libGL.so.1", EntryPoint = "glReadPixels")]
    private static extern void GlReadPixels(int x, int y, int width, int height, uint format, uint type, [Out] byte[] data);

    private readonly record struct ColorGlyphBounds(Rect MixedInk, Rect Emoji, Rect PlainInk, bool HasColor, bool PlainHasColor);
    private readonly record struct Rgba(byte R, byte G, byte B, byte A);
    private sealed class GlyphPixels(RenderSurfaceInfo info, ColorGlyphBounds bounds, byte[] bytes, bool bottomUp)
    {
        internal RenderSurfaceInfo Info => info;
        internal ColorGlyphBounds Bounds => bounds;
        internal Rgba[] Slice(Rect rect)
        {
            var pixels = new List<Rgba>();
            var left = (int)Math.Ceiling(rect.Left * info.ScaleX);
            var top = (int)Math.Ceiling(rect.Top * info.ScaleY);
            var right = (int)Math.Floor(rect.Right * info.ScaleX);
            var bottom = (int)Math.Floor(rect.Bottom * info.ScaleY);
            for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
            {
                var row = bottomUp ? info.PixelHeight - 1 - y : y;
                var i = (row * info.PixelWidth + x) * 4;
                pixels.Add(new(bytes[i], bytes[i + 1], bytes[i + 2], bytes[i + 3]));
            }
            return pixels.ToArray();
        }
        internal int Count(Rect rect, Func<Rgba, bool> predicate) => Slice(rect).Count(predicate);
    }
}
