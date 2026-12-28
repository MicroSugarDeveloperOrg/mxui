using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.GTK.Rendering.OpenGL;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class GtkGalleryScrollResizeTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, DataRow(false, false), DataRow(true, false), DataRow(false, true), DataRow(true, true), TestCategory("GtkDisplay")]
    [Ignore("Deferred GTK3 rapid minimum-size investigation: native viewport can retain an obsolete allocation. See Render/BACKLOG.md, 2026-10-08.")]
    public void GalleryNavigationRemainsPaintedAfterRapidMinimumResize(bool gpu, bool highDpi)
    {
        Gtk3DpiInterop.TryEnablePerMonitorAwareness();
        try { Gtk.Application.Init(); }
        catch (DllNotFoundException e) { Assert.Inconclusive("GTK3 native runtime required: " + e.Message); }
        catch (TypeInitializationException e) when (e.InnerException is DllNotFoundException)
        { Assert.Inconclusive("GTK3 native runtime required: " + e.InnerException.Message); }
        var previous = MxuiApplication.SharedApplication;
        var previousLayout = Environment.GetEnvironmentVariable("MXUI_SAMPLE_LAYOUT");
        Environment.SetEnvironmentVariable("MXUI_SAMPLE_LAYOUT", "desktop");
        Exception? failure = null;
        ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp())
            .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>().UseDisplays<DisplayProvider>()
            .UseTestRenderHost(() => gpu ? new GtkOpenGlRenderSurfaceHost() : new GtkRenderSurfaceHost(),
                gpu ? RenderDrawingMode.NativeGpu : RenderDrawingMode.Software)
            .UseViewHandler(() => new ViewHandlerProvider()).Build();
        var shell = new RenderSampleGalleryWindow(gpu ? renderer => renderer.UseGpu2DRender() : null, e => failure = e)
        { StartPosition = StartPosition.Manual, X = 80, Y = 100 };
        var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        using var css = new Gtk.CssProvider();
        css.LoadFromData("button { background-image: none; background-color: #ff0000; border: none; box-shadow: none; }");
        var buttons = shell.CategoryNavigation.Children.Select(child => (Gtk.Button)child.Handler!.PlatformView!.View!).ToArray();
        foreach (var button in buttons) button.StyleContext.AddProvider(css, Gtk.StyleProviderPriority.Application);
        try
        {
            window.ShowAll(); Settle();
            var display = Gdk.Display.Default;
            var monitors = Enumerable.Range(0, display.NMonitors).Select(display.GetMonitor)
                .OrderByDescending(m => Dpi.OsScaleOfMonitor(m.Handle)).ToArray();
            var monitor = highDpi ? monitors[0] : monitors[^1];
            var geometry = monitor.Geometry;
            window.Move(geometry.X + 40, geometry.Y + 40); Settle();
            TestContext.WriteLine($"Test monitor (highDpi={highDpi}): {geometry}, OS={Dpi.OsScaleOf(window)}, GTK={window.ScaleFactor}, factor={Dpi.FactorOf(window)}");
            for (var cycle = 0; cycle < 2; cycle++)
            foreach (var size in new[] { (1200, 750), (400, 90), (800, 450), (1300, 850) })
            {
                for (var step = 0; step < 20; step++)
                {
                    window.Resize(1300 - (step % 10) * 110, Math.Max(1, 850 - (step % 10) * 110));
                    for (var pending = 0; pending < 20 && Gtk.Application.EventsPending(); pending++) Gtk.Application.RunIteration(false);
                    Thread.Sleep(2);
                }
                window.Resize(size.Item1, size.Item2); Settle();
                Assert.IsNull(failure, failure?.ToString());
                Assert.IsTrue(shell.GalleryShell.Children.Contains(shell.CategoryScroll));
                var scroller = (Gtk.ScrolledWindow)shell.CategoryScroll.Handler!.PlatformView!.View!;
                var viewport = scroller.Child;
                TestContext.WriteLine($"Core: shell={shell.GalleryShell.LayoutRect}, scroll={shell.CategoryScroll.LayoutRect}, viewport={shell.CategoryScroll.ViewportHeight}, nav={shell.CategoryNavigation.LayoutRect}; native scroller={scroller.Allocation}, parent={scroller.Parent!.Allocation}, clip={scroller.Parent!.Clip}");
                Assert.IsTrue(buttons[0].IsMapped && buttons[0].AllocatedWidth > 1);
                TestContext.WriteLine("Stored frame: " + ((System.Collections.IDictionary)typeof(MicroSugar.Mxui.GTK.Layout).GetField("_frames", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(scroller.Parent)!)[scroller.Handle]);
                if (size.Item2 > 400)
                    Assert.IsTrue(viewport.AllocatedHeight > 100, "Restoring the window must restore the native viewport height.");
                Assert.IsTrue(viewport.TranslateCoordinates(window, 0, 0, out var x, out var y));
                TestContext.WriteLine($"{cycle}/{size}: client={shell.ClientWidth}x{shell.ClientHeight}, viewport={viewport.Allocation}, bin={viewport.BinWindow.IsVisible}/{viewport.BinWindow.IsViewable}; button={buttons[0].Allocation}, clip={buttons[0].Clip}, map={buttons[0].IsMapped}");
                if (!OperatingSystem.IsWindows() || viewport.AllocatedHeight < 30) continue;
                var handle = Capture(window.Window.Handle, x, y, Math.Min(180, viewport.AllocatedWidth), Math.Min(120, viewport.AllocatedHeight));
                Assert.AreNotEqual(nint.Zero, handle);
                using var pixels = new Gdk.Pixbuf(handle);
                var red = 0;
                for (var yy = 0; yy < pixels.Height; yy++) for (var xx = 0; xx < pixels.Width; xx++)
                {
                    var offset = yy * pixels.Rowstride + xx * pixels.NChannels;
                    if (Marshal.ReadByte(pixels.Pixels, offset) > 240 && Marshal.ReadByte(pixels.Pixels, offset + 1) < 15 && Marshal.ReadByte(pixels.Pixels, offset + 2) < 15) red++;
                }
                if (red < 20) pixels.Save(System.IO.Path.Combine(TestContext.TestResultsDirectory!, $"navigation-{gpu}-{cycle}-{size.Item1}.png"), "png");
                Assert.IsTrue(red > 20, $"Native navigation disappeared after cycle {cycle}, size {size}; red pixels={red}");
            }
        }
        finally
        {
            window.Destroy();
            try { shell.Dispose(); }
            finally
            {
                Environment.SetEnvironmentVariable("MXUI_SAMPLE_LAYOUT", previousLayout);
                typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
            }
        }
    }

    static void Settle()
    {
        var timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < 300)
        {
            for (var i = 0; i < 100 && Gtk.Application.EventsPending(); i++) Gtk.Application.RunIteration(false);
            Thread.Sleep(1);
        }
    }

    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_pixbuf_get_from_window", CallingConvention = CallingConvention.Cdecl)]
    static extern nint Capture(nint window, int x, int y, int width, int height);
}
