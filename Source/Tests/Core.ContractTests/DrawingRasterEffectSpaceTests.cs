using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Blur and drop shadow parameters are in element space and follow the element's
/// transform, as in WPF, Avalonia, CSS filter and SVG filters.</summary>
[TestClass]
public class DrawingRasterEffectSpaceTests
{
    private const long Budget = 64L * 1024 * 1024;

    [TestMethod]
    [DataRow(1d, 1d, 0d, 2d, 2d, DisplayName = "identity")]
    [DataRow(1.5, 1.5, 0d, 3d, 3d, DisplayName = "DPI 150%")]
    [DataRow(4d, 4d, 0d, 8d, 8d, DisplayName = "scale 4")]
    [DataRow(3d, 1d, 0d, 6d, 2d, DisplayName = "non-uniform scale")]
    [DataRow(3d, 1d, 90d, 2d, 6d, DisplayName = "non-uniform scale then rotate 90")]
    [DataRow(2d, 2d, 30d, 4d, 4d, DisplayName = "uniform scale then rotate 30")]
    public void SigmaFollowsTheLinearPartOfTheTransform(double scaleX, double scaleY, double degrees,
        double expectedX, double expectedY)
    {
        var m = Matrix(scaleX, scaleY, degrees);
        var (x, y) = DrawingRasterEffectSpace.Sigma(2, m.M11, m.M12, m.M21, m.M22);
        Assert.AreEqual(expectedX, x, 1e-9);
        Assert.AreEqual(expectedY, y, 1e-9);
    }

    [TestMethod]
    public void ShadowOffsetIsScaledAndRotatedWithTheElement()
    {
        var scaled = Matrix(4, 4, 0);
        Assert.AreEqual((12d, 8d), DrawingRasterEffectSpace.Offset(3, 2, scaled.M11, scaled.M12, scaled.M21, scaled.M22));
        var rotated = Matrix(2, 2, 90);
        var (x, y) = DrawingRasterEffectSpace.Offset(3, 0, rotated.M11, rotated.M12, rotated.M21, rotated.M22);
        Assert.AreEqual(0, x, 1e-9, "A rotated element casts its shadow in the rotated direction.");
        Assert.AreEqual(6, y, 1e-9);
        Assert.AreEqual((0, 6), DrawingRasterEffectSpace.PixelOffset(3, 0, rotated.M11, rotated.M12, rotated.M21, rotated.M22));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            DrawingRasterEffectSpace.Sigma(2, double.NaN, 0, 0, 1));
    }

    [TestMethod]
    public void EqualDeviationsMatchTheIsotropicKernelsExactly()
    {
        var source = Pattern(37, 23);
        foreach (var sigma in new[] { 0d, .3, 2, 7.5, 70 })
        {
            AssertSame(DrawingRasterEffects.Blur(source, sigma, Budget),
                DrawingRasterEffects.Blur(source, sigma, sigma, Budget), $"blur sigma={sigma}");
            AssertSame(DrawingRasterEffects.DropShadow(source, sigma, 3, -2, Colors.Blue, Budget),
                DrawingRasterEffects.DropShadow(source, sigma, sigma, 3, -2, Colors.Blue, Budget), $"shadow sigma={sigma}");
        }
    }

    [TestMethod]
    [DataRow(3d, 0d)]
    [DataRow(1.5, 6d)]
    [DataRow(70d, 4d)]
    public void SeparateDeviationsBlurEachAxisIndependently(double sigmaX, double sigmaY)
    {
        var source = Pattern(31, 19);
        var blur = DrawingRasterEffects.Blur(source, sigmaX, sigmaY, Budget);
        var radiusX = (int)Math.Ceiling(3 * sigmaX);
        var radiusY = (int)Math.Ceiling(3 * sigmaY);
        Assert.AreEqual(source.PixelWidth + 2 * radiusX, blur.Image.PixelWidth);
        Assert.AreEqual(source.PixelHeight + 2 * radiusY, blur.Image.PixelHeight);
        Assert.AreEqual((-radiusX, -radiusY), (blur.OffsetX, blur.OffsetY));
        // Swapping the axes of the input and of the deviations transposes the result. The kernels
        // round to bytes between the horizontal and vertical passes, so the order may move a channel by 1.
        AssertClose(Transpose(blur), DrawingRasterEffects.Blur(Transpose(source), sigmaY, sigmaX, Budget), "blur transpose");
        var shadow = DrawingRasterEffects.DropShadow(source, sigmaX, sigmaY, 4, 1, Colors.Black, Budget);
        AssertClose(Transpose(shadow),
            DrawingRasterEffects.DropShadow(Transpose(source), sigmaY, sigmaX, 1, 4, Colors.Black, Budget), "shadow transpose");
        var cache = new DrawingRasterEffectCache();
        AssertSame(blur, cache.Blur(source, sigmaX, sigmaY, Budget), "cache");
        Assert.AreNotSame(cache.Blur(source, sigmaX, sigmaY, Budget), cache.Blur(source, sigmaY, sigmaX, Budget),
            "The cache must key on both deviations.");
    }

    private static DrawingTransform Matrix(double scaleX, double scaleY, double degrees)
    {
        // Same order as DrawingContext.ConcatTransform calls: scale first, then rotate.
        var r = degrees * Math.PI / 180;
        var (c, s) = (Math.Cos(r), Math.Sin(r));
        return new DrawingTransform(scaleX * c, scaleX * s, -scaleY * s, scaleY * c, 0, 0);
    }

    private static DrawingImage Pattern(int width, int height)
    {
        var random = new Random(width * 131 + height);
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var i = (y * width + x) * 4;
            var inside = x > 4 && x < width - 6 && y > 3 && y < height - 5;
            pixels[i] = (byte)random.Next(256); pixels[i + 1] = (byte)random.Next(256); pixels[i + 2] = (byte)random.Next(256);
            pixels[i + 3] = inside ? (byte)(128 + random.Next(128)) : (byte)0;
        }
        return DrawingImage.FromRgba32(width, height, pixels);
    }

    private static DrawingRasterEffectResult Transpose(DrawingRasterEffectResult result)
        => new(Transpose(result.Image), result.OffsetY, result.OffsetX);

    private static DrawingImage Transpose(DrawingImage image)
    {
        var source = image.CopyRgba32Pixels();
        var width = image.PixelWidth; var height = image.PixelHeight;
        var pixels = new byte[source.Length];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            Buffer.BlockCopy(source, (y * width + x) * 4, pixels, (x * height + y) * 4, 4);
        return DrawingImage.FromRgba32(height, width, pixels);
    }

    private static void AssertClose(DrawingRasterEffectResult expected, DrawingRasterEffectResult actual, string message)
    {
        Assert.AreEqual((expected.OffsetX, expected.OffsetY), (actual.OffsetX, actual.OffsetY), message);
        Assert.AreEqual((expected.Image.PixelWidth, expected.Image.PixelHeight), (actual.Image.PixelWidth, actual.Image.PixelHeight), message);
        var a = expected.Image.CopyRgba32Pixels(); var b = actual.Image.CopyRgba32Pixels();
        // Compare premultiplied values: straight RGB of a nearly transparent pixel is not meaningful.
        var worst = 0d;
        for (var i = 0; i < a.Length; i += 4)
        for (var c = 0; c < 4; c++)
        {
            var x = c == 3 ? a[i + 3] : a[i + c] * a[i + 3] / 255d;
            var y = c == 3 ? b[i + 3] : b[i + c] * b[i + 3] / 255d;
            worst = Math.Max(worst, Math.Abs(x - y));
        }
        Assert.IsLessThanOrEqualTo(1.5, worst, message);
    }

    private static void AssertSame(DrawingRasterEffectResult expected, DrawingRasterEffectResult actual, string message)
    {
        Assert.AreEqual(expected.OffsetX, actual.OffsetX, message);
        Assert.AreEqual(expected.OffsetY, actual.OffsetY, message);
        Assert.AreEqual(expected.Image.PixelWidth, actual.Image.PixelWidth, message);
        Assert.AreEqual(expected.Image.PixelHeight, actual.Image.PixelHeight, message);
        CollectionAssert.AreEqual(expected.Image.CopyRgba32Pixels(), actual.Image.CopyRgba32Pixels(), message);
    }
}
