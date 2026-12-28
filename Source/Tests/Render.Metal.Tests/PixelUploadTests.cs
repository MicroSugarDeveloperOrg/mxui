using MicroSugar.Mxui.Rendering.Metal;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Metal.Tests;

[TestClass]
public sealed class PixelUploadTests
{
    [TestMethod]
    public void LinearFilteringCannotRevealRgbOfTransparentPixels()
    {
        byte[] rgba = [255, 0, 0, 0, 0, 255, 0, 255];
        var uploaded = MetalPixelUpload.Premultiply(rgba);
        // Halfway between transparent red and opaque green must be translucent
        // green. Red must not enter the bilinear interpolation at all.
        Assert.AreEqual(0d, (uploaded[0] + uploaded[4]) / 2d);
        Assert.AreEqual(127.5, (uploaded[1] + uploaded[5]) / 2d);
        Assert.AreEqual(127.5, (uploaded[3] + uploaded[7]) / 2d);
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 0, 0, 255, 0, 255 }, rgba, "DrawingImage data remains immutable.");
    }
    [TestMethod]
    public void GlyphCoverageIsPremultipliedExactlyOnceBeforeTinting()
    {
        byte[] mask = [255, 255, 255, 128];
        CollectionAssert.AreEqual(new byte[] { 128, 128, 128, 128 }, MetalPixelUpload.Premultiply(mask));
        byte[] transparent = [42, 100, 255, 0];
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, MetalPixelUpload.Premultiply(transparent));
    }
}
