using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void RepeatedSampledBackgroundReusesTilePixelsAcrossOrdinaryFrames(bool skia)
    {
        using var f = new InputRasterFixture(skia); using var css = GalleryAppearance.Create().AttachScope(f.Scene);
        var box = new DrawingBorder { Width = 900, Height = 800, Margin = new Thickness(40),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        using var background = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingBorder>(), [
            DrawingCssBackground.CreateSizeSetter(new DrawingBrushList<DrawingBrushSize>(new DrawingBrushSize(new DrawingLength(80), new DrawingLength(80)))),
            DrawingCssBackground.CreateImageSetter(new DrawingCssBackgroundPart(DrawingCssPaint.Conic(30,
            new DrawingLength(.5, true), new DrawingLength(.5, true),
            new DrawingCssGradientStop(Colors.Red, new DrawingLength(0, true)), new DrawingCssGradientStop(Colors.Blue, new DrawingLength(1, true))),true,false)),
            new DrawingStyleSetter(DrawingElement.BackgroundProperty,DrawingCssBackground.Instance)])]).Attach(box);
        f.Scene.Content = box;
        var previous = RenderPerformanceDiagnostics.Sink; var rasterizations = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "CSS.Gradient.Rasterize") rasterizations++; };
        try
        {
            f.Paint(); Assert.AreEqual(1, rasterizations, "All visible repeats share one sampled tile.");
            rasterizations = 0; var frames = new List<double>(); var allocation = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 10; i++) { var watch = System.Diagnostics.Stopwatch.StartNew(); f.Paint(TimeSpan.Zero); frames.Add(watch.Elapsed.TotalMilliseconds); }
            var repeatedAllocation = (GC.GetAllocatedBytesForCurrentThread() - allocation) / 10d;
            frames.Sort();
            Assert.AreEqual(0, rasterizations, "Unchanged frames must not regenerate pixels per tile or per frame.");
            // Use the same viewport/presentation path as the reference: software
            // Skia's full-frame transport is not a per-background tile allocation.
            box.Background = MicroSugar.Mxui.Media.Brushes.Blue; f.Paint();
            allocation = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 10; i++) f.Paint(TimeSpan.Zero);
            var referenceAllocation = (GC.GetAllocatedBytesForCurrentThread() - allocation) / 10d;
            Console.WriteLine($"CSS repeated conic ({(skia ? "Skia" : "GDI")}, 1100x1400 viewport, 900x800 box): P95={frames[^1]:F2}ms, allocation={repeatedAllocation:F0}B/frame, reference={referenceAllocation:F0}B/frame, delta={repeatedAllocation-referenceAllocation:F0}B/frame");
            Assert.IsTrue(repeatedAllocation - referenceAllocation < 256 * 1024, "Repeated tiles must stay within a 256 KiB incremental managed allocation budget per frame.");
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; }
    }
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void PositionedBackgroundsPaintClipAndApplyHoverLonghandsOnBothBackends(bool skia)
    {
        using var f = new InputRasterFixture(skia);
        using var css = GalleryAppearance.Create().AttachScope(f.Scene);
        var box = new DrawingBorder { Width = 320, Height = 130, FontSize = 20, Margin = new Thickness(40), Child = new DrawingTextBlock { Text = "" },
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        box.StyleClasses.Add("css-background-placement"); f.Scene.Content = box; f.Paint();
        var bounds = SwitchWaveSceneRect(box);
        var paper = BoxPixel(f.Bitmap, bounds.Left + 15, bounds.Top + 5);
        Assert.IsTrue(Math.Abs(paper.R - 230) < 3 && Math.Abs(paper.G - 244) < 3 && paper.B > 250, $"Uncovered color: {paper}");
        var blue = BoxPixel(f.Bitmap, bounds.Left + 230, bounds.Top + 85);
        Assert.IsTrue(blue.B > 230 && blue.R < 145 && blue.G < 150, $"Positioned gradient: {blue}");
        Assert.AreEqual(BoxPixel(f.Bitmap, bounds.Left - 2, bounds.Top - 2), BoxPixel(f.Bitmap, bounds.Left + .5, bounds.Top + .5), "Rounded corners clip every repeated layer.");
        f.Pointer(box, MicroSugar.Mxui.Input.PointerPhase.Moved); f.Paint();
        var centered = BoxPixel(f.Bitmap, bounds.Left + 100, bounds.Top + 65);
        Assert.IsTrue(centered.B > 230 && centered.R < 145 && centered.G < 150, $"Hover longhand override: {centered}");
        Assert.AreEqual(DrawingBrushRepeatMode.NoRepeat, box.BackgroundRepeat[0].X);
        box.FontSize = 30; f.Paint(); Assert.AreEqual(240d, box.BackgroundSize[0].Width!.Value.Resolve(320));
    }
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void GalleryBackgroundAndOriginExamplesAreMountedBoundAndAutomaticallyWithdrawn(bool skia)
    {
        var app = new GallerySampleApp(); using var f = new InputRasterFixture(skia);
        f.Scene.Resources.MergedDictionaries.Add(app.Resources); f.Scene.IsReducedMotionPreferred = false;
        using var css = GalleryAppearance.Create().AttachScope(f.Scene);
        var vm = new GalleryWindowViewModel { SelectedKey = GalleryPageKeys.CssColors };
        var shell = new GalleryShell(); shell.Attach(vm); f.Scene.Content = shell; f.Paint();
        var page = shell.PageHost.Children.OfType<CssColorPage>().Single(); var model = (CssColorPageViewModel)vm.CurrentPage!;
        Assert.AreEqual(DrawingBrushBox.BorderBox, ((DrawingLayoutBrush)page.ClientBorderClip.Background!).Clip[0]);
        Assert.AreEqual(DrawingBrushBox.PaddingBox, ((DrawingLayoutBrush)page.ClientPaddingClip.Background!).Clip[0]);
        Assert.AreEqual(DrawingBrushBox.ContentBox, ((DrawingLayoutBrush)page.ClientContentClip.Background!).Clip[0]);
        Assert.AreEqual(DrawingBrushBox.ContentBox, page.CssAreaLayers.BackgroundOrigin[0]);
        Assert.AreEqual(DrawingBrushBox.PaddingBox, page.CssAreaLayers.BackgroundClip[0]);
        Assert.AreEqual(2, page.CssAreaLayers.BackgroundOrigin.Count);
        Assert.AreEqual(model.PreviewWidth, page.BackgroundPlacement.LayoutRect.Width, 1e-7);
        f.Paint(TimeSpan.FromMilliseconds(750)); var origin = page.OriginMotion.RenderTransformOrigin;
        Assert.IsTrue(origin.X > 0); Assert.AreEqual(ValueSource.Animation, page.OriginMotion.GetValueSource(DrawingElement.RenderTransformOriginProperty));
        model.LengthFontSize = 20; f.Paint(TimeSpan.Zero); Assert.AreEqual(20d, page.OriginMotion.FontSize);
        f.Scene.AnimationsEnabled = false; f.Paint();
        Assert.AreEqual(0d, page.OriginMotion.RenderTransformOrigin.X);
        vm.SelectedKey = GalleryPageKeys.Button; f.Paint();
        Assert.IsNull(page.BackgroundPlacement.Background); Assert.IsNull(page.BackgroundPlacement.BackgroundSize[0].Width);
        Assert.AreEqual(RelativePoint.TopLeft, page.OriginMotion.RenderTransformOrigin);
    }
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void AnimatedRelativeOriginsReachRasterTransformsOnBothBackends(bool skia)
    {
        using var f = new InputRasterFixture(skia); f.Scene.IsReducedMotionPreferred = false;
        using var css = GalleryAppearance.Create().AttachScope(f.Scene);
        var box = new DrawingBorder { Width = 180, Height = 60, FontSize = 20, Margin = new Thickness(100), ClipToBounds = false,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        box.StyleClasses.Add("css-origin-motion"); f.Scene.Content = box; f.Paint();
        var before = DrawingPresentation.GetTransform(box); f.Paint(TimeSpan.FromMilliseconds(750));
        var after = DrawingPresentation.GetTransform(box); Assert.AreNotEqual(before, after);
        var point = after.TransformPoint(new Point(20, 45)); var bounds = SwitchWaveSceneRect(box);
        var pixel = BoxPixel(f.Bitmap, bounds.Left + point.X, bounds.Top + point.Y);
        Assert.IsTrue(Math.Abs(pixel.R - 22) < 3 && Math.Abs(pixel.G - 119) < 3 && pixel.B > 250, $"Origin-transformed fill: {pixel}");
        f.Scene.AnimationsEnabled = false; f.Paint(); Assert.AreNotEqual(ValueSource.Animation, box.GetValueSource(DrawingElement.RenderTransformOriginProperty));
    }
}
