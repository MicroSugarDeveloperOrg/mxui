using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering.OpenGL;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class GtkGpuResizeTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [TestCategory("GtkDisplay")]
    [TestCategory("HardwareGpu")]
    public void FrameworkGalleryGpuSurvivesNativeWindowResize(bool manualPlacement)
    {
        Gtk3DpiInterop.TryEnablePerMonitorAwareness();
        try { Gtk.Application.Init(); }
        catch (DllNotFoundException error) { Assert.Inconclusive("GTK3 native runtime is required: " + error.Message); }
        catch (TypeInitializationException error) when (error.InnerException is DllNotFoundException)
        { Assert.Inconclusive("GTK3 native runtime is required: " + error.InnerException.Message); }
        var previous = MxuiApplication.SharedApplication;
        Exception? failure = null;
        GtkOpenGlRenderSurfaceHost? host = null;
        ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp())
            .Use(() => new ApplicationLifeCycle())
            .UseDispatcher<MxuiDispatcher>()
            .UseDisplays<DisplayProvider>()
            .UseTestRenderHost(() => host = new GtkOpenGlRenderSurfaceHost(), RenderDrawingMode.NativeGpu)
            .UseViewHandler(() => new ViewHandlerProvider()).Build();
        var shell = new RenderSampleGalleryWindow(renderer => renderer.UseGpu2DRender(), error => failure = error);
        if (manualPlacement)
        { shell.StartPosition = StartPosition.Manual; shell.X = 80; shell.Y = 100; shell.Width = 600; shell.Height = 440; }
        var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        try
        {
            Assert.IsNotNull(host);
            var frames = 0;
            host.Frame += (_, _) => frames++;
            window.ShowAll();
            Settle();
            Assert.IsTrue(frames > 0, "The initial gallery must render before any resize.");
            AssertPresentedGallery();
            foreach (var size in new[] { (1000, 700), (1800, 1100), (900, 650), (1200, 800), (1000, 700) })
            {
                var before = frames;
                var previousWidth = host.Info.LogicalSize.Width;
                window.Resize(size.Item1, size.Item2);
                Settle();
                Assert.IsNull(failure, failure?.ToString());
                Assert.IsNull(host.LastError, host.LastError?.ToString());
                Assert.IsTrue(host.IsAvailable && host.IsVisible);
                window.GetSize(out var actualWidth, out var actualHeight);
                TestContext.WriteLine($"Requested {size}, window={actualWidth}x{actualHeight}; host={host.Info.LogicalSize}; frames={frames}/{before}; density={Dpi.FactorOf(window)}");
                Assert.IsTrue(frames > before, $"No new frame after {size}");
                Assert.AreNotEqual(previousWidth, host.Info.LogicalSize.Width, "The gallery allocation must follow the native window.");
                AssertPresentedGallery();
            }
            window.Hide(); Settle();
            Assert.IsFalse(host.IsVisible);
            var hiddenFrames = frames;
            window.ShowAll(); Settle();
            Assert.IsTrue(host.IsAvailable && host.IsVisible);
            Assert.IsTrue(frames > hiddenFrames);
            AssertPresentedGallery();

            void AssertPresentedGallery()
            {
                // The host view is an Overlay so native overlay slots can stack above the GL surface.
                var widget = FindGLArea(((PlatformView<Gtk.Widget>)host.PlatformView).View!);
                Assert.IsNotNull(widget, "The GPU host must present through a GLArea.");
                Assert.IsTrue(widget.TranslateCoordinates(window, 0, 0, out var x, out var y));
                // GL framebuffer readback alone did not detect the broken Overlay:
                // GTK could still composite a uniformly black right-hand region.
                using var painted = new Cairo.ImageSurface(Cairo.Format.Argb32, window.AllocatedWidth, window.AllocatedHeight);
                using (var cr = new Cairo.Context(painted)) window.Draw(cr);
                painted.Flush();
                var colors = new HashSet<int>();
                for (var yy = Math.Max(0, y); yy < Math.Min(painted.Height, y + widget.AllocatedHeight); yy++)
                    for (var xx = Math.Max(0, x); xx < Math.Min(painted.Width, x + widget.AllocatedWidth); xx++)
                        colors.Add(Marshal.ReadInt32(painted.DataPtr, yy * painted.Stride + xx * 4));
                Assert.IsTrue(colors.Count > 5, "GTK composites an empty/black gallery despite a valid GPU frame.");
                if (!OperatingSystem.IsWindows()) return;
                var scale = A3.gtk_widget_get_scale_factor(widget.Handle);
                Assert.IsTrue(scale > 0);
                var visible = VisibleArea(window, widget, x, y, scale);
                var captureHandle = CaptureVisible(window.Window.Handle, x, y, scale, visible);
                Assert.AreNotEqual(nint.Zero, captureHandle);
                using var capture = new Gdk.Pixbuf(captureHandle);
                var nativeColors = new HashSet<int>();
                for (var yy = 0; yy < capture.Height; yy++)
                    for (var xx = 0; xx < capture.Width; xx++)
                    {
                        var offset = yy * capture.Rowstride + xx * capture.NChannels;
                        nativeColors.Add(Marshal.ReadByte(capture.Pixels, offset) |
                            Marshal.ReadByte(capture.Pixels, offset + 1) << 8 | Marshal.ReadByte(capture.Pixels, offset + 2) << 16);
                    }
                TestContext.WriteLine($"Gallery {widget.Allocation}: composited colors={colors.Count}, native colors={nativeColors.Count}, frames={frames}");
                AssertNativeFrame(widget, capture, window, x, y, scale, visible);
                Assert.IsTrue(nativeColors.Count > 5, "The visible native GPU content region is black.");
            }
        }
        finally
        {
            window.Destroy();
            try { shell.Dispose(); }
            finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor, Work;
        public uint Flags;
    }

    [DllImport("libgdk-3-0.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint gdk_win32_window_get_handle(nint window);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(nint hwnd, ref System.Drawing.Point point);

    private System.Drawing.Rectangle VisibleArea(Gtk.Window window, Gtk.Widget widget, int x, int y, int scale)
    {
        var hwnd = gdk_win32_window_get_handle(window.Window.Handle);
        Assert.AreNotEqual(nint.Zero, hwnd);
        var monitor = MonitorFromWindow(hwnd, 2); // MONITOR_DEFAULTTONEAREST, even if fully off-screen
        Assert.AreNotEqual(nint.Zero, monitor);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        Assert.IsTrue(GetMonitorInfo(monitor, ref info));
        var m = info.Monitor;
        var screen = System.Drawing.Rectangle.FromLTRB(m.Left, m.Top, m.Right, m.Bottom);
        var w = info.Work;
        var workArea = System.Drawing.Rectangle.FromLTRB(w.Left, w.Top, w.Right, w.Bottom);
        var origin = new System.Drawing.Point(checked(x * scale), checked(y * scale));
        Assert.IsTrue(ClientToScreen(hwnd, ref origin));
        var area = new System.Drawing.Rectangle(origin.X, origin.Y,
            checked(widget.AllocatedWidth * scale), checked(widget.AllocatedHeight * scale));
        var visible = System.Drawing.Rectangle.Intersect(area, workArea);
        var compared = checked(visible.Width * visible.Height);
        var skipped = checked(area.Width * area.Height - compared);
        TestContext.WriteLine($"clip=rcWork monitor={screen} workArea={workArea} GLArea={area} visible={visible} compared={compared} skippedOutsideWorkArea={skipped}");
        Assert.IsTrue(compared > 0, "No gallery pixels intersect the monitor's work area.");
        visible.Offset(-origin.X, -origin.Y);
        return visible;
    }

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hwnd, nint dc);

    [DllImport("libcairo-2.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint cairo_win32_surface_create(nint dc);

    [DllImport("libgdk-3-0.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint gdk_pixbuf_get_from_surface(nint surface, int x, int y, int width, int height);

    private static nint CaptureVisible(nint window, int x, int y, int scale, System.Drawing.Rectangle visible)
    {
        // GDK window coordinates are whole widget units. A monitor edge can cut through one.
        if (visible.X % scale == 0 && visible.Y % scale == 0 &&
            visible.Width % scale == 0 && visible.Height % scale == 0)
            return Capture(window, x + visible.X / scale, y + visible.Y / scale,
                visible.Width / scale, visible.Height / scale);

        // Read the client DC in physical pixels without rounding away a visible edge or reading past it.
        var hwnd = gdk_win32_window_get_handle(window);
        var dc = GetDC(hwnd);
        Assert.AreNotEqual(nint.Zero, dc);
        try
        {
            var surface = cairo_win32_surface_create(dc);
            Assert.AreNotEqual(nint.Zero, surface);
            try
            {
                return gdk_pixbuf_get_from_surface(surface, x * scale + visible.X, y * scale + visible.Y,
                    visible.Width, visible.Height);
            }
            finally { A3.cairo_surface_destroy(surface); }
        }
        finally { ReleaseDC(hwnd, dc); }
    }

    private void AssertNativeFrame(Gtk.Widget widget, Gdk.Pixbuf capture, Gtk.Window window,
        int xOrigin, int yOrigin, int scale, System.Drawing.Rectangle visible)
    {
        var width = visible.Width;
        var height = visible.Height;
        Assert.AreEqual(width, capture.Width);
        Assert.AreEqual(height, capture.Height);
        Assert.IsTrue(capture.NChannels >= 3);

        A3.gtk_gl_area_make_current(widget.Handle);
        Assert.AreEqual(nint.Zero, A3.gtk_gl_area_get_error(widget.Handle));
        AttachBuffers(widget.Handle);
        // A managed RGBA buffer requires tightly packed rows and no pixel pack buffer.
        foreach (var state in new uint[] { 0x88ED, 0x0D02, 0x0D03, 0x0D04 }) // PBO, row length, skip rows/pixels
        {
            glGetIntegerv(state, out var value);
            Assert.AreEqual(0, value, $"Unexpected GL pack state 0x{state:X}");
        }
        glGetIntegerv(0x0D05, out var alignment); // GL_PACK_ALIGNMENT
        Assert.IsTrue(alignment is 1 or 2 or 4 || (alignment == 8 && width % 2 == 0));
        Assert.AreEqual(0u, glGetError(), "Preparing the GLArea readback failed.");
        var rgba = new byte[checked(width * height * 4)];
        // GL uses bottom-left coordinates. A clipped bottom shifts the first row read.
        var glY = checked(widget.AllocatedHeight * scale - visible.Bottom);
        glReadPixels(visible.Left, glY, width, height, 0x1908, 0x1401, rgba); // RGBA, UNSIGNED_BYTE
        Assert.AreEqual(0u, glGetError(), "Reading the GLArea framebuffer failed.");

        // The framebuffer stores premultiplied RGBA. Compare source-over against the visible RGB.
        // Obtain an independent backdrop only when the GL image contains nonopaque pixels.
        int translucent = 0;
        for (var i = 3; i < rgba.Length; i += 4)
            if (rgba[i] != 255) translucent++;
        TestContext.WriteLine($"nonopaque={translucent}");
        if (translucent > 0)
        {
            using var backdrop = new Cairo.ImageSurface(Cairo.Format.Argb32, width, height);
            var opacity = A3.gtk_widget_get_opacity(widget.Handle);
            try
            {
                A3.gtk_widget_set_opacity(widget.Handle, 0);
                using var cr = new Cairo.Context(backdrop);
                cr.Translate(-xOrigin * scale - visible.Left, -yOrigin * scale - visible.Top);
                cr.Scale(scale, scale);
                window.Draw(cr);
            }
            finally { A3.gtk_widget_set_opacity(widget.Handle, opacity); }
            backdrop.Flush();
            for (var row = 0; row < height; row++)
                for (var col = 0; col < width; col++)
                {
                    var offset = ((height - 1 - row) * width + col) * 4;
                    var alpha = rgba[offset + 3];
                    if (alpha == 255) continue;
                    var bg = Marshal.ReadInt32(backdrop.DataPtr, row * backdrop.Stride + col * 4);
                    Assert.AreEqual(255, (int)((uint)bg >> 24));
                    var raw = Convert.ToHexString(rgba, offset, 4);
                    for (var c = 0; c < 3; c++)
                    {
                        var channel = (bg >> (16 - 8 * c)) & 255;
                        rgba[offset + c] = checked((byte)(rgba[offset + c] + (channel * (255 - alpha) + 127) / 255));
                    }
                    if (translucent < 10)
                        TestContext.WriteLine($"({visible.Left + col},{visible.Top + row}) GL={raw} backdrop={bg:X8} expected={Convert.ToHexString(rgba, offset, 3)}");
                }
        }

        // Compare every pixel, including edges and narrow features.
        // Both paths return RGB8. Allow one rounding step per channel, no missing pixels.
        var pixels = capture.Pixels;
        var channels = capture.NChannels;
        var stride = capture.Rowstride;
        var mismatches = 0;
        string? first = null;
        for (var y = 0; y < height; y++)
        {
            var src = (height - 1 - y) * width * 4; // GL starts at the bottom left.
            var dst = y * stride;
            for (var x = 0; x < width; x++, src += 4, dst += channels)
            {
                var r = Marshal.ReadByte(pixels, dst);
                var g = Marshal.ReadByte(pixels, dst + 1);
                var b = Marshal.ReadByte(pixels, dst + 2);
                if (Math.Abs(r - rgba[src]) <= 1 && Math.Abs(g - rgba[src + 1]) <= 1 &&
                    Math.Abs(b - rgba[src + 2]) <= 1) continue;
                mismatches++;
                first ??= $"({visible.Left + x},{visible.Top + y}) expected=#{rgba[src]:X2}{rgba[src + 1]:X2}{rgba[src + 2]:X2} window=#{r:X2}{g:X2}{b:X2}";
            }
        }
        TestContext.WriteLine($"GL/window RGB8 mismatches={mismatches}/{width * height} {first}");
        Assert.AreEqual(0, mismatches, $"Native gallery differs from the GL frame at {first}");
    }

    [DllImport("libgtk-3-0.dll", EntryPoint = "gtk_gl_area_attach_buffers", CallingConvention = CallingConvention.Cdecl)]
    private static extern void AttachBuffers(nint area);

    [DllImport("opengl32.dll")]
    private static extern void glGetIntegerv(uint name, out int value);

    [DllImport("opengl32.dll")]
    private static extern uint glGetError();

    [DllImport("opengl32.dll")]
    private static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, [Out] byte[] data);

    private static Gtk.Widget? FindGLArea(Gtk.Widget widget)
    {
        if (A3.g_type_check_instance_is_a(widget.Handle, A3.gtk_gl_area_get_type()) != 0) return widget;
        if (A3.g_type_check_instance_is_a(widget.Handle, A3.gtk_container_get_type()) != 0)
            foreach (var child in widget.Children)
                if (FindGLArea(child) is { } found) return found;
        return null;
    }

    private static void Settle()
    {
        var wait = Stopwatch.StartNew();
        while (wait.ElapsedMilliseconds < 500)
        {
            for (var i = 0; i < 100 && Gtk.Application.EventsPending(); i++) Gtk.Application.RunIteration(false);
            Thread.Sleep(1);
        }
    }

    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_pixbuf_get_from_window", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint Capture(nint window, int x, int y, int width, int height);
}
