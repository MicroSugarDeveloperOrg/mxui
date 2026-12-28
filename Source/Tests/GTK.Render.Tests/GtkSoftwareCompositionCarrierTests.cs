using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.NativeWindows;

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void WindowlessSoftwareRetainsOptionalNativeCompositionAndReleasesItsCarrier()
    {
        if (!OperatingSystem.IsWindows() || !WindowsIndependentCompositionFeature.IsAvailable)
            Assert.Inconclusive("This test requires GTK3 Win32 and native composition.");
        InitializeToolkit();
        using var window = new Gtk.Window { Title = "Software composition carrier" };
        using var container = new Fixed();
        using var host = new GtkRenderSurfaceHost();
        var area = (Widget)host.PlatformView.View!;
        window.Add(container); container.Put(area, 20, 30);
        host.SetFrame(new Rect(0, 0, 180, 120));
        window.SetDefaultSize(400, 300);
        try
        {
            ShowWindow(window); window.ShowAll(); Settle();
            Assert.IsFalse(area.HasWindow, "Software must share the GTK parent paint target.");
            var feature = host.GetFeature<IRenderSurfaceIndependentCompositionFeature>() as WindowsIndependentCompositionFeature;
            Assert.IsNotNull(feature, "An explicit native composition request must still be supported.");
            using var layer = feature.CreateLayer(new Rect(0, 0, 40, 30), context =>
                context.FillRectangle(new Rect(0, 0, 40, 30), new MicroSugar.Mxui.Media.Color(255, 0, 80, 200)));
            Assert.IsFalse(area.HasWindow, "Native composition must not change the software widget's window policy.");
            container.Move(area, 50, 60); Settle();
            host.SetFrame(new Rect(0, 0, 200, 130)); Settle();
            HideWindow(window); Settle();
            Assert.IsTrue(feature.IsDisposed, "Hiding must release both the native feature and its carrier.");
            Assert.IsTrue(layer.IsDisposed);
            ShowWindow(window); Settle();
            var restored = host.GetFeature<IRenderSurfaceIndependentCompositionFeature>() as WindowsIndependentCompositionFeature;
            Assert.IsNotNull(restored);
            Assert.AreNotSame(feature, restored);
            Assert.IsFalse(area.HasWindow);
        }
        finally { HideWindow(window); window.Destroy(); }
    }
}
