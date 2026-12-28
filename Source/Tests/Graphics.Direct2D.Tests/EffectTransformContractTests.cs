using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Tests;
using MicroSugar.Mxui.Rendering.Direct2D;

namespace MicroSugar.Mxui.Graphics.Tests;

/// <summary>Blur and drop shadow parameters are in element space and follow
/// the element's transform, as in WPF, Avalonia, CSS filter and SVG filters.</summary>
[TestClass]
public sealed class EffectTransformContractTests
{
    private const int Surface = 320;

    [TestMethod]
    [DataRow(1d, 1d, 0d, 2d, 2d)]
    [DataRow(4d, 4d, 0d, 8d, 8d)]
    [DataRow(3d, 1d, 0d, 6d, 2d)]
    [DataRow(3d, 1d, 90d, 2d, 6d)]
    [DataRow(2d, 2d, 90d, 4d, 4d)]
    public void BlurWidthFollowsTheElementTransform(double scaleX, double scaleY, double degrees,
        double sigmaX, double sigmaY)
    {
        var pixels = Render(scaleX, scaleY, degrees, effects =>
            effects.PushBlur(2, 64L * 1024 * 1024), new Rect(-20, -20, 40, 40));
        var (horizontal, vertical) = EffectTransformProbe.EdgeWidths(
            (x, y) => pixels[(y * Surface + x) * 4 + 3], Surface / 2, Surface / 2);
        Assert.AreEqual(EffectTransformProbe.TenToNinety * sigmaX, horizontal, 1.5, "horizontal edge");
        Assert.AreEqual(EffectTransformProbe.TenToNinety * sigmaY, vertical, 1.5, "vertical edge");
    }

    [TestMethod]
    public void DropShadowOffsetIsScaledAndRotatedWithTheElement()
    {
        var pixels = Render(2, 2, 90, effects =>
            effects.PushDropShadow(0, 8, 0, Colors.Blue, 64L * 1024 * 1024), new Rect(-10, -10, 20, 20));
        // The square covers y 140–180; an element offset of (8, 0) rotated by 90° and scaled by 2
        // moves the shadow 16 pixels down, not to the right. Pixels are BGRA.
        var below = (190 * Surface + Surface / 2) * 4;
        Assert.IsTrue(pixels[below] > 240 && pixels[below + 2] < 16 && pixels[below + 3] > 240, "shadow below the element");
        Assert.AreEqual(0, pixels[(Surface / 2 * Surface + 190) * 4 + 3], "no shadow to the right");
        var center = (Surface / 2 * Surface + Surface / 2) * 4;
        Assert.IsTrue(pixels[center + 2] > 240 && pixels[center] < 16, "source drawn over the shadow");
    }

    private static byte[] Render(double scaleX, double scaleY, double degrees,
        Func<IRasterEffectLayerDrawingContext, IDrawingState> push, Rect square)
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(Surface, Surface), Surface, Surface, 1, 1, 1);
        using (var session = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            var context = session.Context;
            using (context.Save())
            {
                context.ConcatTransform(DrawingTransform.Translation(Surface / 2, Surface / 2));
                context.ConcatTransform(EffectTransformProbe.ScaleThenRotate(scaleX, scaleY, degrees));
                using (push((IRasterEffectLayerDrawingContext)context))
                    context.FillRectangle(square, Colors.Red);
            }
        }
        return GpuPixelProbe.Read(device, output!);
    }
}
