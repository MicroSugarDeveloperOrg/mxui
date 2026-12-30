using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class LargeBoxShadowTests
{
    [TestMethod]
    [DataRow(1440, 960, 1d, false)]
    [DataRow(1920, 1080, 2d, true)]
    [DataRow(2560, 1440, 1.5, true)]
    public void DefaultBudgetRendersPanel(int w, int h, double scale, bool loaded)
    {
        using var scene = new DrawingScene(null);
        var panel = new DrawingBorder { CornerRadius = new CornerRadius(12), Background = Brushes.White,
            BoxShadow = new DrawingBoxShadowCollection(new DrawingBoxShadow(0, 2, 5, 0, Color.FromArgb(15, 28, 48, 80))),
            Child = new DrawingTextBlock { Text = "title" } };
        scene.Content = panel;
        if (loaded) scene.OnLoaded();
        scene.Measure(w, h); scene.Arrange(new Rect(0, 0, w, h)); scene.UpdateLayout();
        var image = DrawingOffscreenRenderer.Render(scene.CreateRenderer(), TestSnapshots.Create(), new DrawingSnapshotOptions(new Size(w, h), scale, scale));
        Assert.AreEqual((int)(w * scale), image.PixelWidth);
        Assert.AreEqual((int)(h * scale), image.PixelHeight);
    }

    [TestMethod]
    [DataRow(1d)]
    [DataRow(1.25)]
    [DataRow(1.5)]
    [DataRow(2.625)]
    public void SlicedMasksMatchWholeImages(double scale)
    {
        foreach (var inset in new[] { false, true })
        {
            var shadows = new DrawingBoxShadowCollection(new DrawingBoxShadow(3.25, -2, 7, 2.5, Colors.Black, inset));
            byte[] Render(long threshold) => TestSnapshots.Capture((int)(360 * scale), (int)(280 * scale),
                context => new DrawingBoxShadowRasterCache(threshold).Draw(context,
                    new Rect(30.25, 29.75, 293.5, 212.25), new CornerRadius(9, 17, 13, 5),
                    new Thickness(1, 2, 3, 4), shadows, Colors.Black, scale, 256L << 20, inset), scale).CopyRgba32Pixels();
            var whole = Render(long.MaxValue);
            Assert.IsTrue(whole.Any(b => b != 0));
            CollectionAssert.AreEqual(whole, Render(1), $"scale={scale} inset={inset}");
        }
    }

    [TestMethod]
    public void ResizingReusesReducedMaskAndOversizedBlurDoesNotHideOtherLayers()
    {
        var builds = 0;
        var skips = 0;
        using var subscription = RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.Stage == "Effects.BoxShadow.Create") builds++;
            if (sample.Stage == "Effects.BoxShadow.Skipped") skips++;
        });
        var cache = new DrawingBoxShadowRasterCache();
        var shadow = new DrawingBoxShadow(0, 3, 8, 1);
        var shadows = new DrawingBoxShadowCollection(shadow);
        TestSnapshots.Capture(100, 100, context =>
        {
            foreach (var width in new[] { 2000, 2400 })
                cache.Draw(context, new Rect(25, 25, width, 1400), new CornerRadius(12), 0, shadows,
                    Colors.Black, 1.25, 256L << 20, false);
        });
        Assert.AreEqual(1, builds);
        var image = TestSnapshots.Capture(100, 100, context =>
            cache.Draw(context, new Rect(25, 25, 2000, 1400), new CornerRadius(12), 0,
                new DrawingBoxShadowCollection(new DrawingBoxShadow(0, 0, 2000), shadow),
                Colors.Black, 1.25, 256L << 20, false));
        Assert.AreEqual(1, skips);
        Assert.IsTrue(image.CopyRgba32Pixels().Any(b => b != 0));
    }

    [TestMethod]
    public void DetachedContentUsesSceneScaleAndBudget()
    {
        byte[] Render(bool loaded)
        {
            using var scene = new DrawingScene(null);
            scene.Content = new DrawingBorder
            {
                Padding = new Thickness(18), Child = new DrawingBorder
                {
                    CornerRadius = new CornerRadius(7), ClipToBounds = false,
                    BoxShadow = new DrawingBoxShadowCollection(new DrawingBoxShadow(1, 2, 6, 2, Colors.Black))
                }
            };
            if (loaded) scene.OnLoaded();
            scene.Measure(120, 90);
            scene.Arrange(new Rect(0, 0, 120, 90));
            return DrawingOffscreenRenderer.Render(scene.CreateRenderer(), TestSnapshots.Create(),
                new DrawingSnapshotOptions(new Size(120, 90), 2, 2)).CopyRgba32Pixels();
        }

        var attached = Render(true);
        Assert.IsTrue(attached.Any(b => b != 0));
        CollectionAssert.AreEqual(attached, Render(false));
    }

    [TestMethod]
    [DataRow(1d, .3, false)]
    [DataRow(1d, .3, true)]
    [DataRow(1d, .5, false)]
    [DataRow(1d, .5, true)]
    [DataRow(1.25, .3, false)]
    [DataRow(1.25, .3, true)]
    [DataRow(1.25, .5, false)]
    [DataRow(1.25, .5, true)]
    [DataRow(1.5, .3, false)]
    [DataRow(1.5, .3, true)]
    [DataRow(1.5, .5, false)]
    [DataRow(1.5, .5, true)]
    [DataRow(2.625, .3, false)]
    [DataRow(2.625, .3, true)]
    [DataRow(2.625, .5, false)]
    [DataRow(2.625, .5, true)]
    public void FractionalTranslationMatchesWholeImage(double scale, double shift, bool inset)
    {
        var shadows = new DrawingBoxShadowCollection(new DrawingBoxShadow(0, 3, 9, 2, Colors.Black, inset));
        byte[] Render(long threshold) => TestSnapshots.Capture((int)(400 * scale), (int)(300 * scale), context =>
        {
            using var state = context.Save();
            context.ConcatTransform(new DrawingTransform(1, 0, 0, 1, shift / scale, shift / scale));
            new DrawingBoxShadowRasterCache(threshold).Draw(context, new Rect(40, 40, 320, 220),
                new CornerRadius(12), 1, shadows, Colors.Black, scale, 256L << 20, inset);
        }, scale).CopyRgba32Pixels();

        var whole = Render(long.MaxValue);
        Assert.IsTrue(whole.Any(b => b != 0));
        CollectionAssert.AreEqual(whole, Render(1));
    }
}
