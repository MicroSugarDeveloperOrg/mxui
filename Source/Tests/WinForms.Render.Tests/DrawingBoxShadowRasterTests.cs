using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels;
using Brushes = MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void EffectsPageReplacementReusesSceneShadowPixelsWithOrdinaryNavigation(bool skia)
    {
        var app = new GallerySampleApp(); using var f = new InputRasterFixture(skia);
        f.Scene.Resources.MergedDictionaries.Add(app.Resources); using var css = GalleryAppearance.Create().AttachScope(f.Scene);
        var vm = new GalleryWindowViewModel { SelectedKey = "button" };
        var shell = new GalleryShell(); shell.Attach(vm); f.Scene.Content = shell; f.Paint();
        var previousSink = RenderPerformanceDiagnostics.Sink; var creations = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Effects.BoxShadow.Create") creations++; };
        try
        {
            vm.SelectedKey = GalleryPageKeys.Effects; f.Paint();
            Assert.IsGreaterThan(0, creations, "The first visit builds its box shadows.");
            var firstPage = shell.PageHost.Children.Single();
            vm.SelectedKey = "button"; f.Paint(); creations = 0;
            vm.SelectedKey = GalleryPageKeys.Effects; f.Paint();
            Assert.AreNotSame(firstPage, shell.PageHost.Children.Single(), "This exercises page replacement, not a cached Gallery view.");
            Assert.AreEqual(0, creations, "Identical decorations survive ordinary page replacement in the scene cache.");
            Assert.IsTrue(SelectWalk(shell.PageHost).OfType<DrawingBorder>().Any(b => b.BoxShadow.Count > 0));
            f.Scene.ReleaseDrawingResources(); f.Paint();
            Assert.IsGreaterThan(0, creations, "Surface resource retirement clears scene and border raster caches.");
        }
        finally { RenderPerformanceDiagnostics.Sink = previousSink; }
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void InsetBoxShadowPaintsAboveBackgroundBelowBorderAndContent(bool skia)
    {
        using var f = new InputRasterFixture(skia);
        var child = new DrawingBorder { Width = 20, Height = 20, Background = Brushes.Blue, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var box = new DrawingBorder { Width = 120, Height = 80, Margin = new Thickness(40), Padding = new Thickness(12),
            Background = Brushes.White, BorderBrush = Brushes.Lime, BorderThickness = 4, CornerRadius = new CornerRadius(12), ClipToBounds = false,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = child,
            BoxShadow = new(new DrawingBoxShadow(0, 0, 0, 80, Colors.Red, true)) };
        f.Scene.Content = box; f.Paint();
        var bounds = SwitchWaveSceneRect(box);
        var borderPixel = BoxPixel(f.Bitmap, bounds.Left + 2, bounds.Top + 40);
        Assert.IsTrue(borderPixel.G > 220 && borderPixel.R < 30, "Inset decoration stays behind the border.");
        var insetPixel = BoxPixel(f.Bitmap, bounds.Left + 6, bounds.Top + 40);
        Assert.IsTrue(insetPixel.R > 220 && insetPixel.G < 30, "Inset paints over the white background.");
        var contentBounds = SwitchWaveSceneRect(child);
        var contentPixel = BoxPixel(f.Bitmap, contentBounds.Left + 10, contentBounds.Top + 10);
        Assert.IsTrue(contentPixel.B > 220 && contentPixel.R < 30, "Inset never darkens user content.");
        var outside = BoxPixel(f.Bitmap, bounds.Left - 3, bounds.Top + 40);
        box.BoxShadow = DrawingBoxShadowCollection.Empty; f.Paint();
        Assert.AreEqual(outside, BoxPixel(f.Bitmap, bounds.Left - 3, bounds.Top + 40));
        var plain = BoxPixel(f.Bitmap, bounds.Left + 6, bounds.Top + 40); Assert.IsTrue(plain.R > 220 && plain.G > 220 && plain.B > 220);
        box.BoxShadow = new(new DrawingBoxShadow(3, 4, 12, 2, Colors.Black, true)); f.Paint();
        var soft = BoxPixel(f.Bitmap, bounds.Left + 6, bounds.Top + 40);
        Assert.IsTrue(soft.R > 0 && soft.R < 220, "Blurred inset has a graded edge.");
        f.Scene.Content = null; f.Scene.Content = box; f.Paint();
        Assert.IsFalse(box.IsDisposed); Assert.AreEqual(soft, BoxPixel(f.Bitmap, bounds.Left + 6, bounds.Top + 40));
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void OuterBoxShadowUsesBoxGeometryCurrentColorAndCssLayerOrder(bool skia)
    {
        using var f = new InputRasterFixture(skia);
        var box = new DrawingBorder { Width = 100, Height = 60, Margin = new Thickness(40), Background = Brushes.Transparent,
            Foreground = Brushes.Red, CornerRadius = new CornerRadius(8), ClipToBounds = false,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        f.Scene.Content = box; f.Paint(); var bounds = SwitchWaveSceneRect(box);
        var center = BoxPixel(f.Bitmap, bounds.Left + 50, bounds.Top + 30);
        var outside = BoxPixel(f.Bitmap, bounds.Left - 3, bounds.Top + 30);
        box.BoxShadow = new(new DrawingBoxShadow(0, 0, 0, 4), new DrawingBoxShadow(0, 0, 0, 8, Colors.Blue)); f.Paint();
        var top = BoxPixel(f.Bitmap, bounds.Left - 3, bounds.Top + 30);
        Assert.IsTrue(top.R > 220 && top.B < 30, "The first shadow is on top; omitted color follows Foreground.");
        var back = BoxPixel(f.Bitmap, bounds.Left - 6, bounds.Top + 30);
        Assert.IsTrue(back.B > 220 && back.R < 30);
        Assert.AreEqual(center, BoxPixel(f.Bitmap, bounds.Left + 50, bounds.Top + 30), "Transparent interiors remain transparent.");
        box.Foreground = Brushes.Lime; f.Paint();
        Assert.IsTrue(BoxPixel(f.Bitmap, bounds.Left - 3, bounds.Top + 30).G > 220);
        box.ClipToBounds = true; f.Paint();
        Assert.AreEqual(outside, BoxPixel(f.Bitmap, bounds.Left - 3, bounds.Top + 30), "Framework explicit clipping stays authoritative.");
    }

    private static System.Drawing.Color BoxPixel(Bitmap bitmap, double x, double y)
        => bitmap.GetPixel((int)Math.Round(x * 1.25), (int)Math.Round(y * 1.25));
}
