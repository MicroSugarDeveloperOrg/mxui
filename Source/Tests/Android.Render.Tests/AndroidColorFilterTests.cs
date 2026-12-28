#if ANDROID
using MicroSugar.Mxui.Android.Rendering;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class AndroidColorFilterTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LineEndsKeepWhitespaceOutsideAlignedText(bool rich)
    {
        var info = new RenderSurfaceInfo(new Size(200, 80), 200, 80, 1, 1, 1);
        new AndroidDrawingSnapshotBackend().Capture(info, context =>
            TextLineEndContract.Verify((IMultilineTextGeometryContext)context, rich, 0.05));
    }

    [TestMethod]
    public void ColorFilterPixelsMatchReference()
    {
        const int size = ColorFilterPixelContract.Size;
        var info = new RenderSurfaceInfo(new Size(size, size), size, size, 1, 1, 1);
        var backend = new AndroidDrawingSnapshotBackend();
        ColorFilterPixelContract.Run(paint => backend.Capture(info, paint));
    }

    [TestMethod]
    public void PixelEffectPixelsMatchReference()
    {
        const int size = PixelEffectPixelContract.Size;
        var info = new RenderSurfaceInfo(new Size(size, size), size, size, 1, 1, 1);
        var backend = new AndroidDrawingSnapshotBackend();
        PixelEffectPixelContract.Run(paint => backend.Capture(info, paint));
    }
}
#endif
