using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Color = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

/// <summary>Visual and brush phase 3: CacheMode (BitmapCache) retains the subtree; changes refresh it; transforms reuse it.</summary>
[TestClass]
public class CachedLayerTests
{
    private sealed class CountingBox : DrawingElement
    {
        internal int Draws; internal Color Fill = Color.FromRgb(255, 0, 0);
        protected override void OnDraw(IDrawingContext context) { Draws++; context.FillRectangle(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), Fill); }
    }

    [TestMethod]
    public void ProjectedFlipReusesTheCachedSubtree()
    {
        using var fixture = new AntDesignInputTests.InputRasterFixture(SecondEngine.On, dpi: 1);
        var box = new CountingBox { Width = 100, Height = 80 };
        var flip = new Rotate3DTransform { AngleY = 20, Depth = 400 };
        var host = new DrawingBorder { Width = 100, Height = 80, Child = box, CacheMode = new BitmapCache(), RenderTransformSource = flip,
            RenderTransformOrigin = new RelativePoint(.5, .5, RelativeUnit.Relative), Margin = new Thickness(50), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        fixture.Scene.Children.Add(host);
        fixture.Paint();
        Assert.AreEqual(1, box.Draws);
        for (var angle = 25; angle <= 45; angle += 10) { flip.AngleY = angle; fixture.Paint(); }
        Assert.AreEqual(1, box.Draws, "Angle changes only re-project the cached subtree.");
        var center = fixture.Bitmap.GetPixel(100, 90);
        Assert.IsTrue(center.R > 200 && center.G < 60, $"The projected card is drawn: {center}");
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void BitmapCacheSkipsUnchangedSubtreesAndFollowsChangesAndTransforms(bool skia)
    {
        using var fixture = new AntDesignInputTests.InputRasterFixture(skia, dpi: 1);
        var box = new CountingBox { Width = 60, Height = 40, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var host = new DrawingBorder { Width = 100, Height = 80, Child = box, CacheMode = new BitmapCache(),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        fixture.Scene.Children.Add(host);
        fixture.Paint();
        Assert.AreEqual(1, box.Draws);
        var center = fixture.Bitmap.GetPixel(30, 20);
        Assert.IsTrue(center.R > 220 && center.G < 40, $"Drawn: {center}");

        fixture.Scene.InvalidateVisual(); fixture.Paint();
        Assert.AreEqual(1, box.Draws, "A full repaint replays the retained layer instead of painting the subtree.");
        center = fixture.Bitmap.GetPixel(30, 20);
        Assert.IsTrue(center.R > 220 && center.G < 40, $"Replayed: {center}");

        box.Fill = Color.FromRgb(0, 0, 255); box.InvalidateVisual(); fixture.Paint();
        Assert.AreEqual(2, box.Draws, "A change inside the subtree refreshes the layer.");
        center = fixture.Bitmap.GetPixel(30, 20);
        Assert.IsTrue(center.B > 220 && center.R < 40, $"Refreshed: {center}");

        host.RenderTransform = DrawingTransform.Translation(200, 0); fixture.Paint();
        Assert.AreEqual(2, box.Draws, "Moving the cached element reuses the layer.");
        var moved = fixture.Bitmap.GetPixel(230, 20);
        Assert.IsTrue(moved.B > 220 && moved.R < 40, $"Moved: {moved}");

        host.CacheMode = null; fixture.Scene.InvalidateVisual(); fixture.Paint();
        Assert.AreEqual(3, box.Draws, "Without CacheMode the subtree paints every frame.");
    }
}
