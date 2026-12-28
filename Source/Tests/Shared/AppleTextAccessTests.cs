using MicroSugar.Mxui.ContractTests;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
#if IOS
using AppleHost = MicroSugar.Mxui.iOS.Rendering.IOSRenderSurfaceHost;
namespace MicroSugar.Mxui.iOS.Rendering.Tests;
#else
using AppleHost = MicroSugar.Mxui.macOS.Rendering.MacOSRenderSurfaceHost;
namespace MicroSugar.Mxui.macOS.Rendering.Tests;
#endif

internal static partial class AppleTextAccessTests
{
    public static void MeasuresBeforeWindowAttachment()
    {
        using var layerOnly = new AppleHost();
        Assert.IsNull(layerOnly.GetFeature<IRenderSurfacePreShowTextLayoutFeature>());
        Assert.IsNull(layerOnly.GetFeature<IRenderSurfaceTransientPreShowTextLayoutFeature>());
        var host = new AppleHost(true);
        using (host)
        {
            var feature = host.GetFeature<IRenderSurfacePreShowTextLayoutFeature>();
            Assert.IsTrue(feature is IRenderSurfaceTransientPreShowTextLayoutFeature);
            using var layout = feature!.CreateTextLayout(TextLayoutAccessContract.Request);
            Assert.IsTrue(layout is not null && layout.Metrics.Size.Height > 0);
        }
        Assert.IsNull(host.GetFeature<IRenderSurfacePreShowTextLayoutFeature>());
        Assert.IsNull(host.GetFeature<IRenderSurfaceTransientPreShowTextLayoutFeature>());
    }

    public static void SurfaceChangesInvalidateLayouts()
    {
        var info = new RenderSurfaceInfo(new Size(120, 40), 120, 40, 1, 1);
        var owner = new AppleTextLayout.SurfaceOwner(() => info);
        using var first = AppleTextLayout.Create(TextLayoutAccessContract.Request, owner, 1);
        Assert.IsTrue(first.IsCurrent);
        info = new RenderSurfaceInfo(info.LogicalSize, 120, 80, 1, 2, 1);
        Assert.IsFalse(first.IsCurrent);
        using var scaled = AppleTextLayout.Create(TextLayoutAccessContract.Request, owner, 1);
        Assert.IsTrue(scaled.IsCurrent);
        Assert.IsTrue(first.TryGetGeometry(out _));
        info = new RenderSurfaceInfo(info.LogicalSize, 120, 80, 1, 2, 2);
        Assert.IsFalse(scaled.IsCurrent);
        Assert.ThrowsExactly<InvalidOperationException>(() => scaled.TryGetGeometry(out _));
    }

    public static void Snapshot()
    {
        using var scene = new DrawingScene(null);
        var probe = new TextLayoutAccessContract.Probe();
        scene.Children.Add(probe);
        scene.RenderToImage(new AppleDrawingSnapshotBackend(), new DrawingSnapshotOptions(new Size(200, 80), 1.5, 1.5));
        CollectionAssert.Contains(probe.Checked, "draw");
        probe.VerifyProvider(scene, "after capture");
        using var layout = TextLayoutAccessContract.CreateLayout(scene);
        scene.SetDetachedTextBackend(null);
        Assert.IsFalse(layout.IsCurrent);
        probe.Kept?.Dispose();
    }

#if IOS
    public static void Software() => Mounted(new AppleHost(true), false);
#else
    public static void Software() => Mounted(new MacOSRenderSurfaceHost(true), false);
#endif
#if MXUI_TEST_METAL_EFFECTS
    public static void NativeMetal() => Mounted(new Metal.AppleMetalRenderSurfaceHost(), true);
#endif
}
