using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct2D;

namespace MicroSugar.Mxui.Graphics.Tests;

/// <summary>Retained CacheMode layers on Direct2D: a recorded command list replays under a later, different transform.</summary>
[TestClass]
public sealed class CachedLayerTests
{
    [TestMethod]
    public void RecordedLayerReplaysUnderAMovedTransform()
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        using var element = new DrawingBorder();
        var key = new EffectLayerKey(element, 1, 1);
        var info = new RenderSurfaceInfo(new Size(200, 100), 400, 200, 2, 2, 1);
        int painted = 0;
        void Frame(double x)
        {
            using var session = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero));
            var context = session.Context; var layers = (ICachedLayerDrawingContext)context;
            using (context.Save())
            {
                context.ConcatTransform(DrawingTransform.Translation(x, 10));
                if (!layers.TryDrawCachedLayer(key, new Rect(0, 0, 40, 30), 1))
                    using (layers.PushCachedLayer(key, new Rect(0, 0, 40, 30), 1, 64L << 20)) { context.FillRectangle(new Rect(0, 0, 40, 30), Colors.Red); painted++; }
            }
        }
        Frame(10);
        Frame(120);
        Assert.AreEqual(1, painted, "The second frame replays the retained layer.");
        var pixels = GpuPixelProbe.Read(device, output!);
        byte R(int x, int y) => pixels[(y * 400 + x) * 4 + 2]; byte A(int x, int y) => pixels[(y * 400 + x) * 4 + 3];
        // Device scale 2: the replayed square covers logical (120..160, 10..40).
        Assert.IsTrue(R(2 * 140, 2 * 25) > 200 && A(2 * 140, 2 * 25) > 200, "Replayed at the new position.");
        Assert.IsTrue(A(2 * 30, 2 * 25) < 20, "Nothing at the old position in the new frame.");
        backend.Dispose();
    }
}
