#if MXUI_TEST_GTK4
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
#else
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
#endif
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering.Hosting;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    [TestMethod, TestCategory("HardwareGpu")]
    public void X11ChildKeepsOpaqueBackgroundDuringAnimation()
    {
        if (!OperatingSystem.IsLinux() || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
            Assert.Inconclusive("Requires Linux X11.");
        InitializeToolkit();
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp<RenderSampleApp>().UseRenderSample()
#if MXUI_TEST_GTK4
                .UseGTK4()
#else
                .UseGTK()
#endif
                .UseRender().Build();
            var root = new DrawingCanvas { Background = Brushes.Blue };
            var target = new DrawingGrid { Width = 100, Height = 80 };
            target.Children.Add(new DrawingBorder { Background = Brushes.Red, CornerRadius = new CornerRadius(20) });
            DrawingCanvas.SetLeft(target, 80);
            DrawingCanvas.SetTop(target, 80);
            root.Children.Add(target);
            var scene = new DrawingScene { Content = root };
            using var body = new DrawingContentView(scene);
            using var shell = new Window { Width = 480, Height = 360, Content = body, ShowActivated = false };
            var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
            try
            {
                shell.Show();
                Settle();
#if MXUI_TEST_GTK4
                if (!window.GetDisplay().GetName().StartsWith(":", StringComparison.Ordinal)) Assert.Inconclusive("Requires X11.");
                var xid = X11Capture.GetId(window.GetSurface()!.Handle.DangerousGetHandle());
#else
                var drawable = X11Capture.GetWindow(window.Handle);
                if (X11Capture.IsX11(drawable, X11Capture.WindowType()) == 0) Assert.Inconclusive("Requires X11.");
                var xid = X11Capture.GetId(drawable);
#endif
                using var capture = new X11Capture(xid);
                var before = capture.Read();
                var fade = DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
                    new(new[] { new DrawingKeyframe<double>(0, .5), new DrawingKeyframe<double>(1, .5) }, TimeSpan.FromSeconds(10)));
                using (var playback = scene.Decorations.StartSubtree(target, new[] { fade }, DrawingAnimationMode.IndependentRequired))
                {
                    Settle();
                    Assert.AreEqual(DrawingDecorationState.Native, playback.State, playback.Reason + playback.LastError);
                    var during = capture.Read();
                    Assert.AreEqual(before.Background, during.Background);
                    Assert.AreEqual(0xff0000u, before.Center);
                    Assert.AreEqual(0x0000ffu, before.Background);
                    Assert.IsTrue(during.Center is 0x80007f or 0x7f0080, $"Expected red over blue, got {during.Center:x6}.");
                }
                Settle();
                Assert.AreEqual(before, capture.Read());
            }
            finally { HideWindow(window); window.Destroy(); }
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    private sealed class X11Capture : IDisposable
    {
        private readonly nint _display = XOpenDisplay(0);
        private readonly nuint _window;
        internal X11Capture(nuint window) => _window = window;
        internal (uint Background, uint Center) Read()
        {
            var image = XGetImage(_display, _window, 0, 0, 200, 200, nuint.MaxValue, 2);
            Assert.AreNotEqual(0, image);
            try { return ((uint)XGetPixel(image, 52, 100) & 0xffffff, (uint)XGetPixel(image, 145, 145) & 0xffffff); }
            finally { XDestroyImage(image); }
        }
        public void Dispose() => XCloseDisplay(_display);
#if MXUI_TEST_GTK4
        [DllImport("libgtk-4.so.1", EntryPoint = "gdk_x11_surface_get_xid")] internal static extern nuint GetId(nint surface);
#else
        [DllImport("libgtk-3.so.0", EntryPoint = "gtk_widget_get_window")] internal static extern nint GetWindow(nint widget);
        [DllImport("libgobject-2.0.so.0", EntryPoint = "g_type_check_instance_is_a")] internal static extern int IsX11(nint instance, nuint type);
        [DllImport("libgdk-3.so.0", EntryPoint = "gdk_x11_window_get_type")] internal static extern nuint WindowType();
        [DllImport("libgdk-3.so.0", EntryPoint = "gdk_x11_window_get_xid")] internal static extern nuint GetId(nint window);
#endif
        [DllImport("libX11.so.6")] private static extern nint XOpenDisplay(nint name);
        [DllImport("libX11.so.6")] private static extern int XCloseDisplay(nint display);
        [DllImport("libX11.so.6")] private static extern nint XGetImage(nint display, nuint window, int x, int y, uint width, uint height, nuint mask, int format);
        [DllImport("libX11.so.6")] private static extern nuint XGetPixel(nint image, int x, int y);
        [DllImport("libX11.so.6")] private static extern int XDestroyImage(nint image);
    }
}
