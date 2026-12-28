using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class Gtk4SurfaceScaleTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void MappedEmptyAllocationDefersCompositionAndCanBecomeVisibleAgain()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");
        using var window = Gtk.Window.New();
        using var host = new Gtk4RenderSurfaceHost();
        var outer = (Gtk.Overlay)host.PlatformView.View!;
        var area = (Gtk.DrawingArea)outer.GetChild()!;
        window.SetDefaultSize(120, 80); window.SetChild(outer); window.Present();
        var refresh = typeof(Gtk4RenderSurfaceHost).GetMethod("RefreshState",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        try
        {
            foreach (var size in new[] { (0, 40), (80, 0), (0, 0), (96, 64), (0, 0), (96, 64) })
            {
                area.Allocate(size.Item1, size.Item2, -1, null);
                refresh.Invoke(host, new object[] { false });
                var empty = size.Item1 == 0 || size.Item2 == 0;
                Assert.AreEqual(!empty, host.IsVisible);
                if (empty)
                {
                    Assert.IsNull(host.GetFeature<MicroSugar.Mxui.Rendering.IRenderSurfaceIndependentCompositionFeature>());
                    Assert.IsNull(host.GetFeature<MicroSugar.Mxui.Rendering.IRenderSurfacePresentedTextInputFeature>());
                }
                else Assert.IsTrue(host.Info.PixelWidth > 0 && host.Info.PixelHeight > 0);
            }
        }
        finally { host.Dispose(); window.Destroy(); }
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void DrawingAreaSurfaceHooksSurviveRealizeAndDispose()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");

        const string traceKey = "MXUI_GTK4_DPI_TRACE_FILE";
        var previousTrace = Environment.GetEnvironmentVariable(traceKey);
        var tracePath = Path.Combine(Path.GetTempPath(), $"mxui-gtk4-render-{Guid.NewGuid():N}.log");
        Environment.SetEnvironmentVariable(traceKey, tracePath);
        try
        {
            using var window = Gtk.Window.New();
            using var host = new Gtk4RenderSurfaceHost();
            window.SetDefaultSize(120, 80);
            var area = host.PlatformView.View as Gtk.Widget
                ?? throw new InvalidOperationException("GTK4 render host did not create a drawing widget.");
            window.SetChild(area);
            window.Present();

            Assert.IsTrue(host.IsAvailable);
            var surface = area.GetNative()?.GetSurface();
            Assert.IsNotNull(surface);
            var gtkScale = Gtk.Functions.CheckVersion(4, 12, 0) is null
                ? surface.GetScale() : area.GetScaleFactor();
            Assert.AreEqual(gtkScale, GtkViewLayout.GetGtkToDeviceScale(area));
            Assert.AreEqual(gtkScale * GtkViewLayout.GetLogicalToGtkScale(area), host.Info.ScaleX);
            var trace = File.ReadAllText(tracePath);
            StringAssert.Contains(trace, "RenderHost=");
            StringAssert.Contains(trace, "Pixels=");
            StringAssert.Contains(trace, "InfoScale=");

            host.Dispose();
            window.Destroy();
        }
        finally
        {
            Environment.SetEnvironmentVariable(traceKey, previousTrace);
            if (File.Exists(tracePath)) File.Delete(tracePath);
        }
    }

    [TestMethod]
    public void FractionalSurfaceScaleUsesFractionalPixelCoverage()
    {
        var info = Gtk4RenderSurfaceHost.CreateInfo(101, 51, 1, 1.5, 3);

        Assert.AreEqual(101d, info.LogicalSize.Width);
        Assert.AreEqual(51d, info.LogicalSize.Height);
        Assert.AreEqual(152, info.PixelWidth);
        Assert.AreEqual(77, info.PixelHeight);
        Assert.AreEqual(1.5d, info.ScaleX);
        Assert.AreEqual(1.5d, info.ScaleY);
    }

    [TestMethod]
    public void WindowsDipConversionAndGtkSurfaceScaleComposeOnce()
    {
        var info = Gtk4RenderSurfaceHost.CreateInfo(150, 90, 1.5, 1, 7);

        Assert.AreEqual(100d, info.LogicalSize.Width);
        Assert.AreEqual(60d, info.LogicalSize.Height);
        Assert.AreEqual(150, info.PixelWidth);
        Assert.AreEqual(90, info.PixelHeight);
        Assert.AreEqual(1.5d, info.ScaleX);
        Assert.AreEqual(7L, info.Generation);
    }
}
