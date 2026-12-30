using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingBoxShadowContractTests
{
    [TestMethod]
    public void CssAndXamlCompileBoxShadowsWithoutRuntimeParsing()
    {
        const string literal = "inset 2px -3px 8px 1px rgb(0 0 0 / 25%), #1677ff80 0 6px 12px -2px";
        var types = new Dictionary<string, string> { ["DrawingBorder"] = "global::MicroSugar.Mxui.DrawControls.DrawingBorder" };
        var properties = new Dictionary<string, DrawingCssPropertySymbol> { ["box-shadow"] = new("global::MicroSugar.Mxui.DrawControls.DrawingBorder.BoxShadowProperty", DrawingCssValueKind.BoxShadow) };
        var objects = new Dictionary<string, DrawingXamlObjectSymbol> { ["DrawingBorder"] = new(types["DrawingBorder"], DrawingXamlContentKind.None, ["box-shadow"]) };
        var css = DrawingCssCompiler.Compile($"DrawingBorder {{ box-shadow: {literal}; }}", "Sample", "Css", types, properties);
        var xaml = DrawingXamlObjectCompiler.Compile($"<DrawingBorder xmlns=\"urn:mxui:drawing\" box-shadow=\"{literal}\" />", "Sample", "Object", objects, properties);
        using var metadata = BuiltInCompilerMetadata.Merge();
        var borderProperties = metadata.RootElement.GetProperty("objects").GetProperty("DrawingBorder").GetProperty("properties").EnumerateArray().Select(p => p.GetString()).ToArray();
        CollectionAssert.Contains(borderProperties, "BoxShadow"); CollectionAssert.Contains(borderProperties, "box-shadow");
        var builtIn = BuiltInCompilerMetadataContractTests.Compile($"<DrawingBorder xmlns=\"urn:mxui:drawing\" BoxShadow=\"{literal}\" />");
        Assert.AreEqual(0, builtIn.Code, builtIn.Errors);
        StringAssert.Contains(builtIn.Generated, "DrawingBorder.BoxShadowProperty");
        foreach (var code in new[] { css, xaml })
        {
            StringAssert.Contains(code, "DrawingBoxShadowCollection(");
            StringAssert.Contains(code, "DrawingBoxShadow(2d, -3d, 8d, 1d,");
            StringAssert.Contains(code, "Color.FromArgb(64, 0, 0, 0), true");
            StringAssert.Contains(code, "DrawingBoxShadow(0d, 6d, 12d, -2d,");
            Assert.IsFalse(code.Contains("Parse(")); Assert.IsFalse(code.Contains("GetProperty("));
        }
        var current = DrawingCssCompiler.Compile("DrawingBorder { box-shadow: 0 0 currentColor; }", "Sample", "Current", types, properties);
        StringAssert.Contains(current, "0d, 0d, 0d, 0d, null, false");
        var none = DrawingCssCompiler.Compile("DrawingBorder { box-shadow: none; }", "Sample", "None", types, properties);
        StringAssert.Contains(none, "DrawingBoxShadowCollection.Empty");
        var legacyRgb = DrawingCssCompiler.Compile("DrawingBorder { box-shadow: 0 0 RGBA(100%, 0%, 0%, 25%); }", "Sample", "Rgb", types, properties);
        StringAssert.Contains(legacyRgb, "Color.FromArgb(64, 255, 0, 0)");
        foreach (var invalid in new[] { "0 0 -1px black", "0 0,", "inset inset 0 0", "0 0 red blue", "1vmin 0", "10% 0", "0", "0 0 0 0 0" })
            Assert.ThrowsExactly<FormatException>(() => DrawingCssCompiler.Compile($"DrawingBorder {{ box-shadow: {invalid}; }}", "Sample", "Invalid", types, properties));
    }

    [TestMethod]
    public void BoxMasksRespectInsetSpreadCornersAndTransparentCenters()
    {
        var context = new ShadowImages(); var cache = new DrawingBoxShadowRasterCache();
        var box = new Rect(0, 0, 40, 30); var corners = new CornerRadius(6);
        cache.Draw(context, box, corners, 2, new(new DrawingBoxShadow(0, 0, 0, 2, Colors.Red)), Colors.Black, 1, 4_000_000, false);
        Assert.AreEqual((byte)255, context.Alpha(-1, 15));
        Assert.AreEqual((byte)0, context.Alpha(20, 15), "Outer shadows are cut out even with a transparent background.");
        Assert.AreEqual((byte)0, context.Alpha(-1, -1), "Rounded outer corners remain rounded.");
        context.Images.Clear();
        cache.Draw(context, box, corners, 2, new(new DrawingBoxShadow(3, 4, 0, 0, Colors.Red, true)), Colors.Black, 1, 4_000_000, true);
        Assert.AreEqual((byte)255, context.Alpha(3, 15)); Assert.AreEqual((byte)255, context.Alpha(20, 3));
        Assert.AreEqual((byte)0, context.Alpha(36, 15)); Assert.AreEqual((byte)0, context.Alpha(20, 15));
        Assert.AreEqual((byte)0, context.Alpha(1, 15), "Inset shadows never cover the border band.");
        context.Images.Clear();
        cache.Draw(context, box, corners, 2, new(new DrawingBoxShadow(0, 0, 0, 24, Colors.Red, true)), Colors.Black, 1, 4_000_000, true);
        Assert.AreEqual((byte)255, context.Alpha(20, 15), "An inset hole collapsed by positive spread fills the padding box.");
    }

    [TestMethod]
    public void MultiShadowPaintOrderCacheAndBudgetAreIndependentOfSubtreePixels()
    {
        var context = new ShadowImages(); var cache = new DrawingBoxShadowRasterCache();
        var shadows = new DrawingBoxShadowCollection(new DrawingBoxShadow(0, 0, 4, 3, Colors.Red), new DrawingBoxShadow(0, 0, 8, 5, Colors.Blue));
        var box = new Rect(0, 0, 40, 30);
        cache.Draw(context, box, CornerRadius.Zero, 0, shadows, Colors.Black, 1.5, 8_000_000, false);
        var pixels = context.Images[0].Image.CopyRgba32Pixels();
        Assert.IsTrue(pixels.Where((_, i) => i % 4 == 2).Any(v => v == 255), "The last declaration paints first (blue).");
        var first = context.Images[0].Image;
        context.Images.Clear(); cache.Draw(context, box, CornerRadius.Zero, 0, shadows, Colors.Black, 1.5, 8_000_000, false);
        Assert.AreSame(first, context.Images[0].Image, "Unchanged box geometry reuses its immutable image.");
        Assert.ThrowsExactly<InvalidOperationException>(() => cache.Draw(context, box, CornerRadius.Zero, 0, shadows, Colors.Black, 1.5, 100, false));
        context.Images.Clear(); cache.Draw(context, box, CornerRadius.Zero, 0, shadows, Colors.Black, 1.5, 8_000_000, false);
        Assert.AreSame(first, context.Images[0].Image, "A failed build leaves the previous cache usable.");
        var source = new[] { new DrawingBoxShadow(0, 0) }; var immutable = new DrawingBoxShadowCollection(source); source[0] = new DrawingBoxShadow(10, 20);
        Assert.AreEqual(0d, immutable[0].OffsetX);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingBoxShadow(0, 0, -1));
        foreach (var scale in new[] { .25, 1d, 1.5 })
        {
            context.Images.Clear(); cache.Draw(context, box, CornerRadius.Zero, 0, shadows, Colors.Black, scale, 8_000_000, false);
            var ink = DrawingBoxShadowRasterCache.GetInkBounds(box, shadows, scale);
            foreach (var layer in context.Images)
            {
                Assert.IsTrue(ink.Left <= layer.Bounds.Left && ink.Top <= layer.Bounds.Top);
                Assert.IsTrue(ink.Right >= layer.Bounds.Right && ink.Bottom >= layer.Bounds.Bottom);
            }
        }
    }

    [TestMethod]
    public void SceneCacheReusesEqualValuesAndSeparatesGeometryColorScaleAndBudget()
    {
        var shared = new DrawingBoxShadowRasterCache.SharedCache();
        var context = new ShadowImages();
        var box = new Rect(0, 0, 40, 30);
        DrawingImage Draw(Rect bounds, CornerRadius corners, double border, DrawingBoxShadow shadow, Color color, double scale = 1, long budget = 4_000_000)
        {
            context.Images.Clear();
            new DrawingBoxShadowRasterCache().Draw(context, bounds, corners, border, new(shadow), color, scale, budget, shadow.IsInset, shared);
            return context.Images.Single().Image;
        }
        var first = Draw(box, new(6), 2, new(0, 0, 4), Colors.Red);
        Assert.AreSame(first, Draw(box, new(6), 2, new(0, 0, 4), Colors.Red), "New controls and equal-valued collections reuse pixels.");
        Assert.AreNotSame(first, Draw(new(1, 0, 40, 30), new(6), 2, new(0, 0, 4), Colors.Red));
        Assert.AreNotSame(first, Draw(box, new(8), 2, new(0, 0, 4), Colors.Red));
        Assert.AreNotSame(first, Draw(box, new(6), 3, new(0, 0, 4), Colors.Red));
        Assert.AreNotSame(first, Draw(box, new(6), 2, new(1, 0, 4), Colors.Red));
        Assert.AreNotSame(first, Draw(box, new(6), 2, new(0, 0, 4, 1), Colors.Red));
        Assert.AreNotSame(first, Draw(box, new(6), 2, new(0, 0, 4, 0, Colors.Blue), Colors.Red));
        Assert.AreNotSame(first, Draw(box, new(6), 2, new(0, 0, 4, 0, null, true), Colors.Red));
        Assert.AreNotSame(first, Draw(box, new(6), 2, new(0, 0, 4), Colors.Blue));
        Assert.AreNotSame(first, Draw(box, new(6), 2, new(0, 0, 4), Colors.Red, 1.5));
        Assert.ThrowsExactly<InvalidOperationException>(() => Draw(box, new(6), 2, new(0, 0, 4), Colors.Red, 1, 100));
        Assert.AreSame(first, Draw(box, new(6), 2, new(0, 0, 4), Colors.Red));
        shared.Clear();
        Assert.AreNotSame(first, Draw(box, new(6), 2, new(0, 0, 4), Colors.Red));
    }

    [TestMethod]
    public void SceneCacheEvictsLeastRecentlyUsedPixelsAndBypassesOversizedEntries()
    {
        DrawingImage Draw(DrawingBoxShadowRasterCache.SharedCache shared, Color color)
        {
            var context = new ShadowImages();
            new DrawingBoxShadowRasterCache().Draw(context, new(0, 0, 20, 10), CornerRadius.Zero, 0,
                new(new DrawingBoxShadow(0, 0, 0, 1, color)), Colors.Black, 1, 1_000_000, false, shared);
            return context.Images.Single().Image;
        }
        var probe = Draw(new(), Colors.Red);
        var bytes = (long)probe.PixelWidth * probe.PixelHeight * 4;
        var cache = new DrawingBoxShadowRasterCache.SharedCache(bytes * 2);
        var red = Draw(cache, Colors.Red); var blue = Draw(cache, Colors.Blue);
        Assert.AreSame(red, Draw(cache, Colors.Red));
        _ = Draw(cache, Colors.Green);
        Assert.AreSame(red, Draw(cache, Colors.Red), "A recently used entry survives eviction.");
        Assert.AreNotSame(blue, Draw(cache, Colors.Blue));
        var tiny = new DrawingBoxShadowRasterCache.SharedCache(bytes - 1);
        Assert.AreNotSame(Draw(tiny, Colors.Red), Draw(tiny, Colors.Red));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingBoxShadowRasterCache.SharedCache(0));
    }

    [TestMethod]
    public void ExpansionIsLocalAndOnlyRebuiltForNewSizes()
    {
        var shared = new DrawingBoxShadowRasterCache.SharedCache();
        var shadows = new DrawingBoxShadowCollection(new DrawingBoxShadow(0, 2, 5), new DrawingBoxShadow(1, 3, 6));
        var creates = 0;
        var expands = 0;
        using var subscription = RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.Stage == "Effects.BoxShadow.Create") creates++;
            if (sample.Stage == "Effects.BoxShadow.Expand") expands++;
        });
        DrawingImage Render(DrawingBoxShadowRasterCache cache, int width)
        {
            var context = new ShadowImages();
            cache.Draw(context, new Rect(0, 0, width, 1200), new CornerRadius(12), 0, shadows,
                Colors.Black, 1, 256L << 20, false, shared);
            Assert.AreEqual(2, context.Images.Count);
            Assert.AreEqual(width + 16, context.Images.Last().Image.PixelWidth);
            return context.Images.Last().Image;
        }

        var first = new DrawingBoxShadowRasterCache();
        var image = Render(first, 1800);
        Assert.AreSame(image, Render(first, 1800));
        Assert.AreNotSame(image, Render(new DrawingBoxShadowRasterCache(), 1800));
        Assert.AreNotSame(image, Render(first, 1900));
        Assert.AreEqual(2, creates);
        Assert.AreEqual(6, expands);
    }

    [TestMethod]
    public void ExpansionAndMaskShareTheLayerBudget()
    {
        // No blur or corners. A 2,048 x 1,280 image reduces to 8 x 8.
        const long bytes = 2048L * 1280 * 4 + 8 * 8 * 4 * 12;
        int Count(long budget)
        {
            var context = new ShadowImages();
            new DrawingBoxShadowRasterCache().Draw(context, new Rect(0, 0, 2048, 1280), CornerRadius.Zero, 0,
                new(new DrawingBoxShadow(0, 0)), Colors.Black, 1, budget, false);
            return context.Images.Count;
        }
        Assert.AreEqual(0, Count(bytes - 1));
        Assert.AreEqual(1, Count(bytes));
    }

    private sealed class ShadowImages : IDrawingContext, IImageDrawingContext
    {
        public List<(DrawingImage Image, Rect Bounds)> Images { get; } = new();
        public void DrawImage(DrawingImage image, Rect source, Rect destination) => Images.Add((image, destination));
        public byte Alpha(double x, double y)
        {
            var (image, bounds) = Images.Last();
            var px = (int)Math.Floor((x - bounds.X) * image.PixelWidth / bounds.Width);
            var py = (int)Math.Floor((y - bounds.Y) * image.PixelHeight / bounds.Height);
            return px < 0 || py < 0 || px >= image.PixelWidth || py >= image.PixelHeight ? (byte)0 : image.CopyRgba32Pixels()[(py * image.PixelWidth + px) * 4 + 3];
        }
        public IDrawingState Save() => throw new NotSupportedException();
        public void ConcatTransform(DrawingTransform transform) => throw new NotSupportedException();
        public void ClipRectangle(Rect bounds) => throw new NotSupportedException();
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) => throw new NotSupportedException();
        public void StrokePath(IDrawingPath path, Color color, double width = 1) => throw new NotSupportedException();
        public void FillRectangle(Rect bounds, Color color) => throw new NotSupportedException();
        public void FillEllipse(Rect bounds, Color color) => throw new NotSupportedException();
        public void DrawLine(Point start, Point end, Color color, double width = 1) => throw new NotSupportedException();
    }
}
