using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingRasterEffectsTests
{
    [TestMethod]
    public void AlphaMaskBlurMatchesRgbaAlphaIncludingFlatRunsAndLargeKernels()
    {
        const int width = 101, height = 27;
        const long budget = 64L * 1024 * 1024;
        var random = new Random(173);
        foreach (var pattern in new[] { 0, 1, 2 })
        {
            var alpha = new byte[width * height];
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                alpha[y * width + x] = pattern switch
                {
                    0 => (byte)random.Next(256),
                    1 => (byte)(x < 10 || x >= 90 || y < 3 || y >= 24 ? 0 : 255),
                    _ => (byte)(y < 9 ? 64 : y < 18 ? 127 : 255)
                };
            var rgba = new byte[alpha.Length * 4];
            for (var i = 0; i < alpha.Length; i++) { rgba[i * 4] = 255; rgba[i * 4 + 3] = alpha[i]; }
            var source = DrawingImage.FromRgba32(width, height, rgba);
            foreach (var sigma in new[] { 0d, .25, .75, 2, 8, 65 })
            {
                var expected = DrawingRasterEffects.Blur(source, sigma, budget);
                var actual = DrawingRasterEffects.BlurAlphaMask(alpha, width, height, sigma, budget);
                Assert.AreEqual(expected.Image.PixelWidth, actual.Width);
                Assert.AreEqual(expected.Image.PixelHeight, actual.Height);
                Assert.AreEqual(-expected.OffsetX, actual.Radius);
                var pixels = expected.Image.CopyRgba32Pixels();
                for (var i = 0; i < actual.Pixels.Length; i++)
                    Assert.AreEqual(pixels[i * 4 + 3], actual.Pixels[i], $"pattern={pattern}, sigma={sigma}, pixel={i}");
            }
        }
        Assert.ThrowsExactly<InvalidOperationException>(() => DrawingRasterEffects.BlurAlphaMask(new byte[100], 10, 10, 4, 100));
    }

    [TestMethod]
    public void BlurExpandsBoundsAndAvoidsTransparentColorBleed()
    {
        var source = DrawingImage.FromRgba32(2, 1,
            new byte[] { 255, 0, 0, 255, 0, 255, 0, 0 });
        var result = DrawingRasterEffects.Blur(source, 1, 1_000_000);
        Assert.AreEqual(-3, result.OffsetX);
        Assert.AreEqual(-3, result.OffsetY);
        Assert.AreEqual(8, result.Image.PixelWidth);
        Assert.AreEqual(7, result.Image.PixelHeight);
        var pixels = result.Image.CopyRgba32Pixels();
        var center = (3 * 8 + 3) * 4;
        Assert.IsGreaterThan((byte)0, pixels[center + 3]);
        Assert.IsLessThan((byte)255, pixels[center + 3]);
        Assert.AreEqual((byte)255, pixels[center]);
        Assert.AreEqual((byte)0, pixels[center + 1]);
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255, 0, 255, 0, 0 }, source.CopyRgba32Pixels());
    }

    [TestMethod]
    public void ShadowUnionsOffsetBoundsAndCompositesSourceAboveMask()
    {
        var source = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 0, 0, 255 });
        var result = DrawingRasterEffects.DropShadow(source, 0, 2, 1,
            Color.FromArgb(128, 0, 0, 0), 1_000_000);
        Assert.AreEqual(0, result.OffsetX);
        Assert.AreEqual(0, result.OffsetY);
        Assert.AreEqual(3, result.Image.PixelWidth);
        Assert.AreEqual(2, result.Image.PixelHeight);
        var pixels = result.Image.CopyRgba32Pixels();
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, pixels[..4]);
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 128 }, pixels[20..24]);
        var left = DrawingRasterEffects.DropShadow(source, 0, -2, -1,
            Color.FromArgb(128, 0, 0, 0), 1_000_000);
        Assert.AreEqual(-2, left.OffsetX);
        Assert.AreEqual(-1, left.OffsetY);
    }

    [TestMethod]
    public void InvalidParametersAndInsufficientBudgetFailBeforeAllocation()
    {
        var source = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 0, 0, 255 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            DrawingRasterEffects.Blur(source, double.NaN, 1_000_000));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            DrawingRasterEffects.Blur(source, DrawingRasterEffects.MaximumSigmaPixels + 1, 1_000_000));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingRasterEffects.Blur(source, 2, 128));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingRasterEffects.DropShadow(source, 2, 0, 0, Colors.Black, 128));
    }

    [TestMethod]
    public void HighDpiSigmaUsesBoundedLargeKernelForBlurAndShadow()
    {
        // A logical sigma of 40 remains valid at 200% scaling (80 physical pixels).
        _ = new DrawingBlurEffect(40);
        var rgba = new byte[20 * 20 * 4];
        for (var i = 0; i < rgba.Length; i += 4)
        { rgba[i] = 255; rgba[i + 3] = 255; }
        var source = DrawingImage.FromRgba32(20, 20, rgba);
        const double physicalSigma = 80;
        const long budget = 64L * 1024 * 1024;
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingRasterEffects.Blur(source, physicalSigma, 1_000_000));
        var blurred = DrawingRasterEffects.Blur(source, physicalSigma, budget);
        Assert.AreEqual(-240, blurred.OffsetX);
        Assert.AreEqual(500, blurred.Image.PixelWidth);
        var blurPixels = blurred.Image.CopyRgba32Pixels();
        var center = (250 * 500 + 250) * 4;
        Assert.IsGreaterThan((byte)0, blurPixels[center + 3]);
        Assert.IsLessThan((byte)255, blurPixels[center + 3]);
        Assert.AreEqual((byte)255, blurPixels[center]);
        Assert.AreEqual((byte)0, blurPixels[center + 1]);
        Assert.IsGreaterThan((byte)0, blurPixels[(250 * 500 + 215) * 4 + 3]);
        var cache = new DrawingRasterEffectCache(4_000_000);
        Assert.AreSame(cache.Blur(source, physicalSigma, budget),
            cache.Blur(source, physicalSigma, budget));

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingRasterEffects.DropShadow(source, physicalSigma, 10, -6, Colors.Blue, 1_000_000));
        var shadow = DrawingRasterEffects.DropShadow(source, physicalSigma, 10, -6,
            Colors.Blue, budget);
        Assert.AreEqual(-230, shadow.OffsetX);
        Assert.AreEqual(-246, shadow.OffsetY);
        var shadowPixels = shadow.Image.CopyRgba32Pixels();
        var sourceIndex = ((-shadow.OffsetY) * shadow.Image.PixelWidth - shadow.OffsetX) * 4;
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 },
            shadowPixels[sourceIndex..(sourceIndex + 4)]);
        var haloIndex = ((10 - shadow.OffsetY) * shadow.Image.PixelWidth + 30 - shadow.OffsetX) * 4;
        Assert.IsGreaterThan((byte)0, shadowPixels[haloIndex + 3]);
        Assert.AreEqual((byte)255, shadowPixels[haloIndex + 2]);
    }

    [TestMethod]
    public void EffectCacheReusesIdenticalPixelsButInvalidatesChangedContentAndScale()
    {
        var cache = new DrawingRasterEffectCache(1_000_000);
        var red = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 0, 0, 255 });
        var samePixels = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 0, 0, 255 });
        var blue = DrawingImage.FromRgba32(1, 1, new byte[] { 0, 0, 255, 255 });
        var first = cache.Blur(red, 1, 1_000_000);
        Assert.AreSame(first, cache.Blur(samePixels, 1, 1_000_000));
        Assert.AreEqual(1L, cache.HitCount);
        Assert.AreNotSame(first, cache.Blur(blue, 1, 1_000_000));
        Assert.AreNotSame(first, cache.Blur(red, 1.5, 1_000_000));
        Assert.ThrowsExactly<InvalidOperationException>(() => cache.Blur(red, 1, 128));
        var shadow = cache.DropShadow(red, 1, 2, 0, Colors.Black, 1_000_000);
        Assert.AreSame(shadow, cache.DropShadow(samePixels, 1, 2, 0, Colors.Black, 1_000_000));
        Assert.AreNotSame(shadow, cache.DropShadow(red, 1, 3, 0, Colors.Black, 1_000_000));
        Assert.AreNotSame(shadow, cache.DropShadow(red, 1, 2, 0, Colors.Blue, 1_000_000));
        cache.Clear();
        Assert.AreNotSame(first, cache.Blur(red, 1, 1_000_000));
    }

    [TestMethod]
    public void AlternatingButtonStatesReuseShadowsWithoutAccumulatingAlpha()
    {
        var cache = new DrawingRasterEffectCache(1_000_000);
        var normal = new byte[] { 38, 91, 145, 255 };
        var hovered = new byte[] { 51, 112, 168, 255 };
        DrawingRasterEffectResult? normalResult = null;
        DrawingRasterEffectResult? hoveredResult = null;
        byte[]? normalPixels = null;
        byte[]? hoveredPixels = null;
        for (var frame = 0; frame < 200; frame++)
        {
            // A native layer captures a fresh image on each frame, even for the same pixels.
            var isHovered = frame % 2 != 0;
            var source = DrawingImage.FromRgba32(1, 1, isHovered ? hovered : normal);
            var result = cache.DropShadow(source, 1.5, 3, 4,
                Color.FromArgb(160, 35, 45, 70), 1_000_000);
            var pixels = result.Image.CopyRgba32Pixels();
            if (isHovered)
            {
                if (hoveredResult is null) { hoveredResult = result; hoveredPixels = pixels; }
                else { Assert.AreSame(hoveredResult, result); CollectionAssert.AreEqual(hoveredPixels!, pixels); }
            }
            else
            {
                if (normalResult is null) { normalResult = result; normalPixels = pixels; }
                else { Assert.AreSame(normalResult, result); CollectionAssert.AreEqual(normalPixels!, pixels); }
            }
        }
        Assert.AreEqual(2L, cache.MissCount);
        Assert.AreEqual(198L, cache.HitCount);
    }

    [TestMethod]
    public void BlurredShadowOnlyFiltersAlphaAndPreservesSourceColor()
    {
        var source = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 0, 0, 255 });
        var result = DrawingRasterEffects.DropShadow(source, 1, 2, 0,
            Color.FromArgb(255, 0, 0, 255), 1_000_000);
        var pixels = result.Image.CopyRgba32Pixels();
        var sourceIndex = ((-result.OffsetY) * result.Image.PixelWidth - result.OffsetX) * 4;
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, pixels[sourceIndex..(sourceIndex + 4)]);
        var shadowIndex = ((-result.OffsetY) * result.Image.PixelWidth + 2 - result.OffsetX) * 4;
        Assert.IsGreaterThan((byte)0, pixels[shadowIndex + 3]);
        Assert.AreEqual((byte)255, pixels[shadowIndex + 2]);
    }

    [TestMethod]
    public void BoundedLayerMapsRotatedBoundsAndClampsToTarget()
    {
        var mapped = DrawingEffectLayerBounds.Map(new Rect(0, 0, 10, 5),
            0, 1, -1, 0, 20, 10, 100, 100);
        Assert.AreEqual(13, mapped.X);
        Assert.AreEqual(8, mapped.Y);
        Assert.AreEqual(9, mapped.Width);
        Assert.AreEqual(14, mapped.Height);
        var clipped = DrawingEffectLayerBounds.Map(new Rect(0, 0, 5, 5),
            1, 0, 0, 1, -2, -2, 100, 100);
        Assert.AreEqual(0, clipped.X);
        Assert.AreEqual(0, clipped.Y);
        Assert.AreEqual(5, clipped.Width);
    }

}
