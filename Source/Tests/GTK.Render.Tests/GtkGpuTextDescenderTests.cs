using System.Runtime.InteropServices;
using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.OpenGL;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public sealed unsafe class GtkGpuTextDescenderTests
{
    private const uint GL_FRAMEBUFFER = 0x8D40;
    private const uint GL_COLOR_ATTACHMENT0 = 0x8CE0;
    private const uint GL_TEXTURE_2D = 0x0DE1;
    private const uint GL_RGBA = 0x1908;
    private const uint GL_RGBA8 = 0x8058;
    private const uint GL_UNSIGNED_BYTE = 0x1401;
    private const uint GL_COLOR_BUFFER_BIT = 0x00004000;

    [DllImport("libGL.so.1")] private static extern void glGenFramebuffers(int n, uint* ids);
    [DllImport("libGL.so.1")] private static extern void glDeleteFramebuffers(int n, uint* ids);
    [DllImport("libGL.so.1")] private static extern void glBindFramebuffer(uint target, uint framebuffer);
    [DllImport("libGL.so.1")] private static extern void glGenTextures(int n, uint* textures);
    [DllImport("libGL.so.1")] private static extern void glDeleteTextures(int n, uint* textures);
    [DllImport("libGL.so.1")] private static extern void glBindTexture(uint target, uint texture);
    [DllImport("libGL.so.1")] private static extern void glTexImage2D(uint target, int level, int internalformat, int width, int height, int border, uint format, uint type, nint pixels);
    [DllImport("libGL.so.1")] private static extern void glFramebufferTexture2D(uint target, uint attachment, uint textarget, uint texture, int level);
    [DllImport("libGL.so.1")] private static extern void glViewport(int x, int y, int width, int height);
    [DllImport("libGL.so.1")] private static extern void glClearColor(float r, float g, float b, float a);
    [DllImport("libGL.so.1")] private static extern void glClear(uint mask);
    [DllImport("libGL.so.1")] private static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, byte* data);

    private static void RunInGlContext(Action<OpenGlDrawingBackend> body)
    {
        try { Gtk.Application.Init(); }
        catch (DllNotFoundException error) { Assert.Inconclusive("GTK3 native runtime is required: " + error.Message); }
        catch (TypeInitializationException error) when (error.InnerException is DllNotFoundException)
        { Assert.Inconclusive("GTK3 native runtime is required: " + error.InnerException.Message); }

        using var window = new Gtk.Window("C464 GL Test");
        var area = Widget.FromHandle(Abi.gtk_gl_area_new(), NativeOwnership.Transfer);
        GlArea.Configure(area.Handle, depth: true, alpha: false);
        window.SetDefaultSize(320, 120);
        window.Add(area);
        window.ShowAll();
        try
        {
            for (int i = 0; i < 40; i++) { Abi.gtk_main_iteration_do(0); Thread.Sleep(5); }
            if (!GlArea.MakeCurrent(area.Handle))
                Assert.Inconclusive("Hardware GL context is unavailable on this display.");

            OpenGlDrawingBackend device;
            try { device = new OpenGlDrawingBackend(); }
            catch (NotSupportedException error) { Assert.Inconclusive(error.Message); return; }

            using (device)
                body(device);
        }
        finally
        {
            window.Hide();
            for (int i = 0; i < 10; i++) Abi.gtk_main_iteration_do(0);
        }
    }

    private static byte[] RenderToOffscreenFbo(OpenGlDrawingBackend device, RenderSurfaceInfo info, IOpenGlTextRasterizer rasterizer, object owner, Action<IDrawingContext> draw)
    {
        uint fbo = 0, tex = 0;
        glGenTextures(1, &tex);
        glGenFramebuffers(1, &fbo);
        try
        {
            glBindTexture(GL_TEXTURE_2D, tex);
            glTexImage2D(GL_TEXTURE_2D, 0, (int)GL_RGBA8, info.PixelWidth, info.PixelHeight, 0, GL_RGBA, GL_UNSIGNED_BYTE, 0);
            glBindFramebuffer(GL_FRAMEBUFFER, fbo);
            glFramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, tex, 0);
            glViewport(0, 0, info.PixelWidth, info.PixelHeight);
            glClearColor(1f, 1f, 1f, 1f);
            glClear(GL_COLOR_BUFFER_BIT);

            using (var session = device.BeginDraw(info, rasterizer, owner))
            {
                session.Context.FillRectangle(new Rect(info.LogicalSize), Colors.White);
                draw(session.Context);
            }

            var raw = new byte[info.PixelWidth * info.PixelHeight * 4];
            fixed (byte* ptr = raw)
                glReadPixels(0, 0, info.PixelWidth, info.PixelHeight, GL_RGBA, GL_UNSIGNED_BYTE, ptr);

            // Flip Y from OpenGL bottom-up to top-down row order.
            var topDown = new byte[raw.Length];
            int stride = info.PixelWidth * 4;
            for (int y = 0; y < info.PixelHeight; y++)
                Buffer.BlockCopy(raw, (info.PixelHeight - 1 - y) * stride, topDown, y * stride, stride);
            return topDown;
        }
        finally
        {
            glBindFramebuffer(GL_FRAMEBUFFER, 0);
            glDeleteFramebuffers(1, &fbo);
            glDeleteTextures(1, &tex);
        }
    }

    private static (int MinY, int MaxY) FindDarkInkY(byte[] rgba, int width, int height, int x0, int y0, int x1, int y1)
    {
        x0 = Math.Clamp(x0, 0, width); x1 = Math.Clamp(x1, 0, width);
        y0 = Math.Clamp(y0, 0, height); y1 = Math.Clamp(y1, 0, height);
        int minY = y1, maxY = -1;
        for (int y = y0; y < y1; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                int o = (y * width + x) * 4;
                if (rgba[o] < 200 || rgba[o + 1] < 200 || rgba[o + 2] < 200)
                {
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                    break;
                }
            }
        }
        return (minY, maxY);
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    [TestCategory("HardwareGpu")]
    public void FractionalHeightAndFittedOriginPreserveBottomDescenderRow() => RunInGlContext(device =>
    {
        // Regression test for C464: when layout.Metrics.Size.Height * scale is fractional
        // (e.g. 16.408 dp at 1.0, 1.46, 1.9, 2.0) or origin.Y rounds upward under pixel fitting,
        // the bottom physical descender row (ceil(H * scale) - 1) must not be clipped by the GPU quad or fitting clip.
        var owner = new object();
        var rasterizer = new BottomRowDescenderRasterizer(new Size(48.0, 16.408));
        double[] scales = [1.0, 1.46, 1.9, 2.0];
        double[] physicalOriginsY = [7.5, 7.6, 8.0];

        foreach (double scale in scales)
        {
            int pw = (int)Math.Ceiling(120 * scale);
            int ph = (int)Math.Ceiling(40 * scale);
            var info = new RenderSurfaceInfo(new Size(pw / scale, ph / scale), pw, ph, scale, 1);
            int tileHeight = (int)Math.Ceiling(16.408 * scale);

            foreach (double physY in physicalOriginsY)
            {
                double originY = physY / scale;
                int expectedFittedY = (int)Math.Floor(physY + 0.5);
                int expectedMaxInkY = expectedFittedY + tileHeight - 1;

                var gpuPixels = RenderToOffscreenFbo(device, info, rasterizer, owner, ctx =>
                {
                    var text = (ITextLayoutContext)ctx;
                    using var layout = text.CreateTextLayout(new TextLayoutRequest("Agjpy 居中", FontDescriptor.Default));
                    text.DrawTextLayout(layout, new Point(10.0, originY), Colors.Black);
                });

                var (_, gpuMaxY) = FindDarkInkY(gpuPixels, pw, ph, 0, 0, pw, ph);
                Assert.AreEqual(expectedMaxInkY, gpuMaxY,
                    $"Scale {scale:F2}, physOriginY={physY:F1}: GPU clipped bottom descender row (expected maxY={expectedMaxInkY}, actual={gpuMaxY}).");
            }
        }
    });

    [TestMethod]
    [TestCategory("GtkDisplay")]
    [TestCategory("HardwareGpu")]
    public void SoftwareAndGpuDescenderBottomEdgesMatchAcrossScalesAndControls() => RunInGlContext(device =>
    {
        double[] scales = [1.0, 1.46, 1.9, 2.0];
        using var rasterizer = new TestCairoGlyphRasterizer();
        var owner = new object();

        foreach (double scale in scales)
        {
            VerifyControl("TextBox32", scale, 240, 32, () => new DrawingTextBox
            {
                Text = "Agjpy 居中", Width = 240, Height = 32,
                TextAlignment = TextLayoutAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left
            }, excludeBorder: true);

            VerifyControl("TextBox24", scale, 240, 24, () => new DrawingTextBox
            {
                Text = "Agjpy 居中", Width = 240, Height = 24,
                TextAlignment = TextLayoutAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left
            }, excludeBorder: true);

            VerifyControl("TextBlock", scale, 240, 32, () => new DrawingTextBlock
            {
                Text = "Agjpy 居中", FontSize = 14
            }, excludeBorder: false);
        }

        void VerifyControl(string name, double scale, double w, double h, Func<DrawingElement> factory, bool excludeBorder)
        {
            int pw = Math.Max(1, (int)Math.Round(w * scale));
            int ph = Math.Max(1, (int)Math.Round(h * scale));
            var info = new RenderSurfaceInfo(new Size(w, h), pw, ph, scale, 1);

            var swEl = factory();
            using var swScene = new DrawingScene { Content = swEl };
            swScene.Styles.Add(new AntDesignTheme());
            var swPixels = RenderSoftwareScene(info, swScene);

            var gpuEl = factory();
            using var gpuScene = new DrawingScene { Content = gpuEl };
            gpuScene.Styles.Add(new AntDesignTheme());
            var gpuPixels = RenderGpuScene(device, info, rasterizer, owner, gpuScene);

            int x0 = excludeBorder ? (int)(30 * scale) : 0;
            int x1 = excludeBorder ? (int)((w - 30) * scale) : pw;
            int y0 = excludeBorder ? (int)Math.Ceiling(2 * scale) : 0;
            int y1 = excludeBorder ? (int)Math.Floor((h - 2) * scale) : ph;

            var (swMinY, swMaxY) = FindDarkInkY(swPixels, pw, ph, x0, y0, x1, y1);
            var (gpuMinY, gpuMaxY) = FindDarkInkY(gpuPixels, pw, ph, x0, y0, x1, y1);

            Assert.IsTrue(swMaxY > swMinY, $"{name}@{scale:F2}: Software rendered no text ink.");
            Assert.IsTrue(gpuMaxY > gpuMinY, $"{name}@{scale:F2}: GPU rendered no text ink.");
            Assert.IsTrue(Math.Abs(gpuMaxY - swMaxY) <= 1,
                $"{name}@{scale:F2}: GPU descender bottom ({gpuMaxY}) diverged from Software ({swMaxY}) by > 1 physical pixel.");
        }
    });

    private static byte[] RenderSoftwareScene(RenderSurfaceInfo info, DrawingScene scene)
    {
        using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, info.PixelWidth, info.PixelHeight);
        using (var cairo = new Cairo.Context(surface))
        {
            cairo.Scale(info.ScaleX, info.ScaleY);
            var host = new CallbackSurface(info, () =>
            {
                var session = new GtkDrawingSession(cairo, info, new object(), static () => { });
                session.Context.FillRectangle(new Rect(info.LogicalSize), Colors.White);
                return session;
            });
            var renderer = scene.CreateRenderer();
            renderer.Attach(host);
            renderer.Resize(info);
            try
            {
                scene.Arrange(new Rect(info.LogicalSize));
                renderer.Render(new(1, TimeSpan.Zero, TimeSpan.FromMilliseconds(16)));
            }
            finally { renderer.Detach(); }
        }
        surface.Flush();
        var data = surface.Data;
        var rgba = new byte[info.PixelWidth * info.PixelHeight * 4];
        for (int y = 0; y < info.PixelHeight; y++)
            for (int x = 0; x < info.PixelWidth; x++)
            {
                int src = y * surface.Stride + x * 4;
                int dst = (y * info.PixelWidth + x) * 4;
                rgba[dst] = data[src + 2];
                rgba[dst + 1] = data[src + 1];
                rgba[dst + 2] = data[src];
                rgba[dst + 3] = data[src + 3];
            }
        return rgba;
    }

    private static byte[] RenderGpuScene(OpenGlDrawingBackend device, RenderSurfaceInfo info, IOpenGlTextRasterizer rasterizer, object owner, DrawingScene scene)
    {
        uint fbo = 0, tex = 0;
        glGenTextures(1, &tex);
        glGenFramebuffers(1, &fbo);
        try
        {
            glBindTexture(GL_TEXTURE_2D, tex);
            glTexImage2D(GL_TEXTURE_2D, 0, (int)GL_RGBA8, info.PixelWidth, info.PixelHeight, 0, GL_RGBA, GL_UNSIGNED_BYTE, 0);
            glBindFramebuffer(GL_FRAMEBUFFER, fbo);
            glFramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, tex, 0);
            glViewport(0, 0, info.PixelWidth, info.PixelHeight);

            var host = new CallbackSurface(info, () =>
            {
                var session = device.BeginDraw(info, rasterizer, owner);
                session.Context.FillRectangle(new Rect(info.LogicalSize), Colors.White);
                return session;
            });
            var renderer = scene.CreateRenderer();
            renderer.Attach(host);
            renderer.Resize(info);
            try
            {
                scene.Arrange(new Rect(info.LogicalSize));
                renderer.Render(new(1, TimeSpan.Zero, TimeSpan.FromMilliseconds(16)));
            }
            finally { renderer.Detach(); }

            var raw = new byte[info.PixelWidth * info.PixelHeight * 4];
            fixed (byte* ptr = raw)
                glReadPixels(0, 0, info.PixelWidth, info.PixelHeight, GL_RGBA, GL_UNSIGNED_BYTE, ptr);

            var topDown = new byte[raw.Length];
            int stride = info.PixelWidth * 4;
            for (int y = 0; y < info.PixelHeight; y++)
                Buffer.BlockCopy(raw, (info.PixelHeight - 1 - y) * stride, topDown, y * stride, stride);
            return topDown;
        }
        finally
        {
            glBindFramebuffer(GL_FRAMEBUFFER, 0);
            glDeleteFramebuffers(1, &fbo);
            glDeleteTextures(1, &tex);
        }
    }

    private sealed class CallbackSurface(RenderSurfaceInfo info, Func<IDrawingSession> beginDraw) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => beginDraw();
    }

    private sealed class BottomRowDescenderRasterizer(Size size) : IOpenGlTextRasterizer
    {
        public TextLayout Create(TextLayoutRequest request, object owner, long generation)
            => new StubLayout(request, size);

        public DrawingImage Rasterize(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation)
        {
            int w = checked((int)Math.Ceiling(region.Width * scaleX));
            int h = checked((int)Math.Ceiling(region.Height * scaleY));
            var rgba = new byte[w * h * 4];
            // Fill rows 1..h-1 with solid glyph mask ink so the bottom row (h - 1) carries real descender ink.
            for (int y = Math.Min(1, h - 1); y < h; y++)
                for (int x = 2; x < Math.Max(3, w - 2); x++)
                {
                    int o = (y * w + x) * 4;
                    rgba[o] = rgba[o + 1] = rgba[o + 2] = rgba[o + 3] = 255;
                }
            return DrawingImage.FromOwnedRgba32(w, h, rgba);
        }

        public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation) => new(0, 0, 1, size.Height);
        public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation) => 0;
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation) => [];

        private sealed class StubLayout(TextLayoutRequest request, Size size)
            : TextLayout(request, new TextLayoutMetrics(size, [new TextLineMetrics(0, request.Text.Length, 0, 0, size.Width, size.Height, size.Height * 0.78)]))
        {
            protected override void DisposeCore() { }
        }
    }

    private sealed class TestCairoGlyphRasterizer : IOpenGlTextRasterizer, IMultilineDrawingGlyphRasterizer, IDrawingGlyphLayoutValidator, IDisposable
    {
        private readonly Cairo.ImageSurface _measure = new(Cairo.Format.Argb32, 1, 1);
        private readonly Cairo.Context _context;
        public TestCairoGlyphRasterizer() => _context = new(_measure);
        public TextLayout Create(TextLayoutRequest request, object owner, long generation) => GtkTextLayout.Create(_context, request, owner, generation);
        private static GtkTextLayout Native(TextLayout layout) => (GtkTextLayout)layout;
        public void ValidateTextLayout(TextLayout layout, object owner, long generation) => Native(layout).ValidateContext(owner, generation);
        public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation) => Native(layout).GetCaretBounds(owner, generation, position);
        public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position, object owner, long generation) => Native(layout).GetCaretBounds(owner, generation, position);
        public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation) => Native(layout).HitTestTextPosition(owner, generation, point);
        public TextHitTestResult HitTestText(TextLayout layout, Point point, object owner, long generation) => Native(layout).HitTestText(owner, generation, point);
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation) => Native(layout).GetTextRangeBounds(owner, generation, start, length);

        public DrawingImage Rasterize(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation)
        {
            ValidateTextLayout(layout, owner, generation);
            int width = checked((int)Math.Ceiling(Math.Min(1024, region.Width * scaleX)));
            int height = checked((int)Math.Ceiling(Math.Min(1024, region.Height * scaleY)));
            using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, width, height);
            using (var context = new Cairo.Context(surface))
            {
                context.Scale(scaleX, scaleY);
                context.Translate(-region.X, -region.Y);
                Native(layout).Draw(context, owner, generation, new Point(0, 0), Colors.White, null);
            }
            surface.Flush();
            var data = surface.Data;
            var rgba = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int src = y * surface.Stride + x * 4;
                    int dst = (y * width + x) * 4;
                    rgba[dst] = rgba[dst + 1] = rgba[dst + 2] = 255;
                    rgba[dst + 3] = data[src + 3];
                }
            return DrawingImage.FromOwnedRgba32(width, height, rgba);
        }

        public void Dispose() { _context.Dispose(); _measure.Dispose(); }
    }
}
