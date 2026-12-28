using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.ContractTests;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct2D;

namespace MicroSugar.Mxui.Graphics.Tests;

/// <summary>Color filters and pixel effects give the pixels that every back end has to give.</summary>
[TestClass]
public sealed class EffectPixelTests
{
    [TestMethod]
    public void ColorFiltersMatchTheReference() => ColorFilterPixelContract.Run(Render);

    [TestMethod]
    public void PixelEffectsMatchTheReference() => PixelEffectPixelContract.Run(Render);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TextLineEndsMatchTheContract(bool rich)
        => Render(context => TextLineEndContract.Verify((IMultilineTextGeometryContext)context, rich, .05));

    private static DrawingImage Render(Action<IDrawingContext> paint)
    {
        const int size = 16;
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        using (var session = backend.BeginGpuDraw(new RenderSurfaceInfo(new Size(size, size), size, size, 1, 1, 1), new(1, TimeSpan.Zero, TimeSpan.Zero)))
            paint(session.Context);
        var pixels = GpuPixelProbe.Read(device, output!); // premultiplied BGRA
        for (var i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
            int alpha = pixels[i + 3]; if (alpha is 0 or 255) continue;
            for (var c = i; c < i + 3; c++) pixels[c] = (byte)Math.Min(255, (pixels[c] * 255 + alpha / 2) / alpha);
        }
        return DrawingImage.FromRgba32(size, size, pixels);
    }
}
