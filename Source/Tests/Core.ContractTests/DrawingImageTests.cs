using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class DrawingImageTests
{
    [TestMethod]
    public void PixelContractIsRgba32StraightAlphaSrgb()
    {
        var image = DrawingImage.FromRgba32(1, 1, new byte[] { 10, 20, 30, 40 });

        Assert.AreEqual(DrawingPixelFormat.Rgba32, image.PixelFormat);
        Assert.AreEqual(DrawingAlphaMode.Straight, image.AlphaMode);
        Assert.AreEqual(DrawingColorSpace.Srgb, image.ColorSpace);
        CollectionAssert.AreEqual(new byte[] { 10, 20, 30, 40 }, image.CopyRgba32Pixels());
    }

    [TestMethod]
    public void RgbaInputAndOutputAreIndependentSnapshots()
    {
        var input = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var image = DrawingImage.FromRgba32(2, 1, input);
        input[0] = 99;
        var copy = image.CopyRgba32Pixels();
        copy[1] = 99;
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, image.CopyRgba32Pixels());
    }

    [TestMethod]
    public void PrivateCaptureBufferTransfersWithoutAnotherCopy()
    {
        var capture = new byte[] { 10, 20, 30, 40 };
        var image = DrawingImage.FromOwnedRgba32(1, 1, capture);
        Assert.AreSame(capture, image.PixelsForReadOnlyUse);
        var publicCopy = image.CopyRgba32Pixels();
        Assert.AreNotSame(capture, publicCopy);
        CollectionAssert.AreEqual(capture, publicCopy);
        Assert.ThrowsExactly<ArgumentException>(() => DrawingImage.FromOwnedRgba32(2, 1, capture));
    }

    [TestMethod]
    public void DimensionsDataLengthAndSourceRectangleAreValidated()
    {
        var widthError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => DrawingImage.FromRgba32(0, 1, Array.Empty<byte>()));
        Assert.AreEqual("pixelWidth", widthError.ParamName);
        var heightError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => DrawingImage.FromRgba32(1, 0, Array.Empty<byte>()));
        Assert.AreEqual("pixelHeight", heightError.ParamName);
        var pixelsError = Assert.ThrowsExactly<ArgumentNullException>(
            () => DrawingImage.FromRgba32(1, 1, null!));
        Assert.AreEqual("rgba32", pixelsError.ParamName);
        var lengthError = Assert.ThrowsExactly<ArgumentException>(
            () => DrawingImage.FromRgba32(1, 1, Array.Empty<byte>()));
        Assert.AreEqual("rgba32", lengthError.ParamName);
        var overflowError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => DrawingImage.FromRgba32(int.MaxValue, int.MaxValue, Array.Empty<byte>()));
        Assert.AreEqual("pixelWidth", overflowError.ParamName);

        var image = DrawingImage.FromRgba32(2, 3, new byte[24]);
        image.ValidateSourceRectangle(new Rect(0, 0, 2, 3));
        image.ValidateSourceRectangle(Rect.Zero);
        image.ValidateSourceRectangle(new Rect(2, 3, 0, 0));
        foreach (var invalid in new[]
        {
            new Rect(-1, 0, 1, 1),
            new Rect(0, 0, 3, 1),
            new Rect(0, 0, double.NaN, 1),
            new Rect(double.MaxValue, 0, double.MaxValue, 1),
        })
        {
            var sourceError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
                () => image.ValidateSourceRectangle(invalid));
            Assert.AreEqual("source", sourceError.ParamName);
        }
    }
}
