using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct2D;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class BoundedEffectTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SmallEffectsUseLocalBudgetAndRestoreTransformAndClip(bool shadow)
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(256, 256), 512, 512, 2, 2, 1);
        for (var index = 0; index < 10; index++)
        using (var session = backend.BeginGpuDraw(info, new(index + 1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            var context = session.Context;
            var effects = (IBoundedRasterEffectLayerDrawingContext)context;
            using (context.Save())
            {
                context.ConcatTransform(DrawingTransform.Translation(20, 20));
                context.ClipRectangle(new Rect(0, 0, 45, 45));
                using (shadow ? effects.PushDropShadow(2, 10, 0, Colors.Black, 65536, new Rect(0, 0, 20, 20))
                              : effects.PushBlur(2, 65536, new Rect(0, 0, 20, 20)))
                    context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Red);
            }
            context.FillRectangle(new Rect(0, 0, 2, 2), Colors.Green);
        }
        var pixels = GpuPixelProbe.Read(device, output!);
        var center = (60 * 512 + 60) * 4;
        Assert.IsTrue(pixels[center + 2] > 240, "Local target origin and DPI must retain the source.");
        var tail = (60 * 512 + (shadow ? 98 : 85)) * 4;
        Assert.IsTrue(pixels[tail + 3] > 0, "Blur/shadow must extend past the source bounds.");
        Assert.AreEqual(Colors.Green.G, pixels[1], "Parent transform and clip must be restored.");
        Assert.AreEqual(0, pixels[(60 * 512 + 140) * 4 + 3], "The parent clip must apply to the effect.");
        backend.Dispose();
        Assert.AreEqual(0L, device.AllocatedSurfaceBytes);
        Assert.IsFalse(device.IsDisposed);
    }

    [TestMethod]
    public void NestedCaptureUsesParentLocalCoordinatesAndRejectsBudgetBeforeDrawing()
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(128, 128), 256, 256, 2, 2, 1);
        using (var session = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            var context = session.Context;
            var effects = (IBoundedRasterEffectLayerDrawingContext)context;
            Assert.ThrowsExactly<InvalidOperationException>(() => effects.PushBlur(2, 1, new Rect(0, 0, 20, 20)));
            using (context.Save())
            {
                context.ConcatTransform(DrawingTransform.Translation(30, 30));
                using (effects.PushBlur(0, 131072, new Rect(0, 0, 30, 30)))
                {
                    context.ConcatTransform(DrawingTransform.Translation(8, 8));
                    using (effects.PushBlur(1, 32768, new Rect(0, 0, 10, 10)))
                        context.FillRectangle(new Rect(0, 0, 10, 10), Colors.Blue);
                }
            }
        }
        var pixels = GpuPixelProbe.Read(device, output!);
        Assert.IsTrue(pixels[(86 * 256 + 86) * 4] > 240, "Nested targets must not lose their local origin.");
        Assert.AreEqual(0, pixels[(10 * 256 + 10) * 4 + 3]);
    }
}
