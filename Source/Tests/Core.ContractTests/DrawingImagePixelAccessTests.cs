using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingImagePixelAccessTests
{
    [TestMethod]
    public void PixelsComeFromAndGoToMemoryOfTheCaller()
    {
        var source = Enumerable.Range(0, 4 * 3 * 2 + 4).Select(i => (byte)i).ToArray();
        var image = DrawingImage.FromRgba32(3, 2, source.AsSpan(4));
        source[4] = 99;
        var target = new byte[4 * 3 * 2 + 1];
        image.CopyRgba32Pixels(target);
        CollectionAssert.AreEqual(Enumerable.Range(4, 24).Select(i => (byte)i).Append((byte)0).ToArray(), target);
        target[0] = 77;
        Assert.AreEqual(4, image.CopyRgba32Pixels()[0], "The image does not share memory with the caller.");
    }

    [TestMethod]
    public void WrongSizesAreRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => DrawingImage.FromRgba32(3, 2, new byte[23].AsSpan()));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingImage.FromRgba32(0, 2, new byte[24].AsSpan()));
        var image = DrawingImage.FromRgba32(3, 2, new byte[24]);
        Assert.ThrowsExactly<ArgumentException>(() => image.CopyRgba32Pixels(new byte[23]));
        image.CopyRgba32Pixels(new byte[24]);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Span<byte> memory = stackalloc byte[24];
        image.CopyRgba32Pixels(memory);
        Assert.AreEqual(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
