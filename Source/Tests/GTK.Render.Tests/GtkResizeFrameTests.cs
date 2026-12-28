using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering.OpenGL;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using System.Diagnostics;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class GtkResizeFrameTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// The first frame presented after the window's client size changed already uses the new content size.
    /// </summary>
    [TestMethod]
    [TestCategory("GtkDisplay")]
    [TestCategory("HardwareGpu")]
    public void FirstFrameAfterNativeResizeUsesTheNewContentSize()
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
        var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        try
        {
            Assert.IsNotNull(host);
            var clock = new Stopwatch();
            double clientWidth = 0, hostWidth = 0, layoutAt = -1, newFrameAt = -1;
            var staleFrames = 0;
            host.Frame += (_, _) =>
            {
                if (!clock.IsRunning || newFrameAt >= 0) return;
                if (shell.ClientWidth != clientWidth && layoutAt < 0) layoutAt = clock.Elapsed.TotalMilliseconds;
                if (host.Info.LogicalSize.Width != hostWidth) newFrameAt = clock.Elapsed.TotalMilliseconds;
                else if (shell.ClientWidth != clientWidth) staleFrames++;
            };
            window.ShowAll();
            Pump(() => false, 700);
            var stale = new List<string>();
            foreach (var (width, height) in new[] { (1000, 700), (1300, 850), (900, 650), (1200, 800), (1000, 700) })
            {
                (clientWidth, hostWidth, layoutAt, newFrameAt, staleFrames) = (shell.ClientWidth, host.Info.LogicalSize.Width, -1, -1, 0);
                clock.Restart();
                window.Resize(width, height);
                Pump(() => newFrameAt >= 0, 3000);
                clock.Stop();
                TestContext.WriteLine($"{width}x{height}: first frame after layout {layoutAt:F1} ms, first frame at new size {newFrameAt:F1} ms, stale frames {staleFrames}, host {hostWidth} -> {host.Info.LogicalSize.Width}");
                Assert.IsNull(failure, failure?.ToString());
                Assert.IsNull(host.LastError, host.LastError?.ToString());
                Assert.IsTrue(newFrameAt >= 0, $"No frame used the new content size after {width}x{height}.");
                if (staleFrames > 0) stale.Add($"{width}x{height}: {staleFrames}");
                Pump(() => false, 200);
            }
            Assert.AreEqual(0, stale.Count, "Frames presented with the previous content size: " + string.Join(", ", stale));
        }
        finally
        {
            window.Destroy();
            try { shell.Dispose(); }
            finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
        }
    }

    private static void Pump(Func<bool> done, int milliseconds)
    {
        var wait = Stopwatch.StartNew();
        while (!done() && wait.ElapsedMilliseconds < milliseconds)
        {
            for (var i = 0; i < 100 && !done() && Gtk.Application.EventsPending(); i++) Gtk.Application.RunIteration(false);
            Thread.Sleep(1);
        }
    }
}
