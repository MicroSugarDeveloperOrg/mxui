using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.ContractTests;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;

namespace WinForms.Render.Tests;

/// <summary>Color filters and pixel effects on GDI+.</summary>
[TestClass]
public sealed class GdiEffectPixelTests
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
        => new WinFormsDrawingSnapshotBackend().Capture(new RenderSurfaceInfo(new MicroSugar.Mxui.Size(16, 16), 16, 16, 1, 1, 1), paint);
}
