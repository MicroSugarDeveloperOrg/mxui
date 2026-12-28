using System.Drawing;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Tests;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Colors = MicroSugar.Mxui.Media.Colors;
using Size = MicroSugar.Mxui.Size;

namespace MicroSugar.Mxui.ContractTests;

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
        using var target = new Bitmap(Surface, Surface, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(target))
        using (var session = new WinFormsDrawingSession(graphics,
                   new RenderSurfaceInfo(new Size(Surface, Surface), Surface, Surface, 1, 1), () => { }))
        using (session.Save())
        {
            session.ConcatTransform(DrawingTransform.Translation(Surface / 2, Surface / 2));
            session.ConcatTransform(EffectTransformProbe.ScaleThenRotate(scaleX, scaleY, degrees));
            using (((IRasterEffectLayerDrawingContext)session).PushBlur(2, 64L * 1024 * 1024))
                session.Context.FillRectangle(new Rect(-20, -20, 40, 40), Colors.Red);
        }
        var (horizontal, vertical) = EffectTransformProbe.EdgeWidths((x, y) => target.GetPixel(x, y).A,
            Surface / 2, Surface / 2);
        Assert.AreEqual(EffectTransformProbe.TenToNinety * sigmaX, horizontal, 1.5, "horizontal edge");
        Assert.AreEqual(EffectTransformProbe.TenToNinety * sigmaY, vertical, 1.5, "vertical edge");
    }

    [TestMethod]
    public void DropShadowOffsetIsScaledAndRotatedWithTheElement()
    {
        using var target = new Bitmap(Surface, Surface, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(target))
        using (var session = new WinFormsDrawingSession(graphics,
                   new RenderSurfaceInfo(new Size(Surface, Surface), Surface, Surface, 1, 1), () => { }))
        using (session.Save())
        {
            session.ConcatTransform(DrawingTransform.Translation(Surface / 2, Surface / 2));
            session.ConcatTransform(EffectTransformProbe.ScaleThenRotate(2, 2, 90));
            using (((IRasterEffectLayerDrawingContext)session).PushDropShadow(0, 8, 0, Colors.Blue, 64L * 1024 * 1024))
                session.Context.FillRectangle(new Rect(-10, -10, 20, 20), Colors.Red);
        }
        // The square covers y 140–180; an element offset of (8, 0) rotated by 90° and scaled by 2
        // moves the shadow 16 pixels down, not to the right.
        Assert.AreEqual(Color.Blue.ToArgb(), target.GetPixel(Surface / 2, 190).ToArgb(), "shadow below the element");
        Assert.AreEqual(0, target.GetPixel(190, Surface / 2).A, "no shadow to the right");
        Assert.AreEqual(Color.Red.ToArgb(), target.GetPixel(Surface / 2, Surface / 2).ToArgb(), "source drawn over the shadow");
    }
}
