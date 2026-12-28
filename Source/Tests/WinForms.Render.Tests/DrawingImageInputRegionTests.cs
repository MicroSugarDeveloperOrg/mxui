using MicroSugar.Mxui.WinForms.Render.Tests;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Size = MicroSugar.Mxui.Size;
using Point = MicroSugar.Mxui.Point;

namespace WinForms.Render.Tests;

[TestClass]
public sealed partial class DrawingImageInputRegionTests
{
    [TestMethod]
    public void ProjectionHonorsStretchCropThresholdSamplingAndSnapshotReuse()
    {
        var image = Pixels(4, 2, (x, _) => x < 2 ? (byte)255 : (byte)64);
        var cache = new DrawingImageInputRegion();
        var fill = cache.Get(image, new(200, 200), ImageStretch.Fill, 100, ImageSampling.Nearest);
        Assert.IsTrue(fill.Contains(new(.2, .5))); Assert.IsFalse(fill.Contains(new(.8, .5)));
        Assert.AreSame(fill, cache.Get(image, new(200, 200), ImageStretch.Fill, 100, ImageSampling.Nearest));
        var contain = cache.Get(image, new(200, 200), ImageStretch.Uniform, 100, ImageSampling.Nearest);
        Assert.IsFalse(contain.Contains(new(.2, .1))); Assert.IsTrue(contain.Contains(new(.2, .5)));
        var natural = cache.Get(image, new(200, 200), ImageStretch.None, 0);
        Assert.IsFalse(natural.Contains(new(.4, .5))); Assert.IsTrue(natural.Contains(new(.5, .5)));
        var crop = cache.Get(image, new(200, 200), ImageStretch.UniformToFill, 100, ImageSampling.Nearest);
        Assert.IsTrue(crop.Contains(new(.2, .1))); Assert.IsFalse(crop.Contains(new(.8, .9)));
        Assert.IsTrue(cache.Get(image, new(200, 200), ImageStretch.Fill, 16).Contains(new(.8, .5)));
        Assert.AreEqual(0, cache.Get(null, new(200, 200), ImageStretch.Fill, 0).Primitives.Count);
        Assert.ThrowsExactly<InvalidOperationException>(() => cache.Get(image, new(20_000, 20_000), ImageStretch.Fill, 0));
    }

    [PerformanceBudget, TestMethod]
    public void UnchangedImageGeometryHasBoundedConstantTimeReuse()
    {
        var cache = new DrawingImageInputRegion(); var image = Pixels(360, 300, (x, _) => x < 180 ? (byte)255 : (byte)0);
        var first = cache.Get(image, new(360, 300), ImageStretch.Fill, 16);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 50_000; i++) Assert.AreSame(first, cache.Get(image, new(360, 300), ImageStretch.Fill, 16));
        timer.Stop();
        Console.WriteLine($"Retained image input cache: 50000 hits in {timer.Elapsed.TotalMilliseconds:0.00} ms (microbenchmark, not full sample acceptance).");
        Assert.IsTrue(timer.Elapsed < TimeSpan.FromSeconds(1));
    }

    [TestMethod]
    public void StaticSourceReplacementRoundedClippingAndExplicitGeometryInvalidateTheNativeSnapshot()
    {
        using var scene = new DrawingScene { NeedsWindowInputRegion = () => true };
        var view = new DrawingImageView { SourceLoader = new Loader(), Source = ImageSource.FromBytes(new byte[] { 1 }), Stretch = ImageStretch.Fill, Width = 200, Height = 200, IsDecorative = true };
        DrawingWindow.SetImageAlphaThreshold(view, 16); scene.Content = view;
        Paint(scene); var first = scene.WindowInputRegion!;
        Assert.IsFalse(DrawingSemanticTree.Contains(scene, view));
        Assert.IsTrue(DrawingVisualGeometry.Contains(scene, view));
        Assert.IsTrue(first.Contains(new(.2, .5)), $"Image {view.LayoutRect}; image mask {view.GetWindowInputGeometry(16).Contains(new(.2, .5))}; scene mask {first.Primitives.Count}; visible {view.IsVisible}/{view.IsHitTestVisible}"); Assert.IsFalse(first.Contains(new(.8, .5)));
        Paint(scene); Assert.AreSame(first, scene.WindowInputRegion);
        view.Source = ImageSource.FromBytes(new byte[] { 2 }); Paint(scene);
        Assert.IsFalse(scene.WindowInputRegion!.Contains(new(.2, .5))); Assert.IsTrue(scene.WindowInputRegion.Contains(new(.8, .5)));
        view.CornerRadius = new(60); Paint(scene);
        Assert.IsFalse(scene.WindowInputRegion!.Contains(new(.99, .01)));
        DrawingWindow.SetInputGeometry(view, new(new WindowShapeRectangle(new Rect(0, 0, .2, 1)))); Paint(scene);
        Assert.IsTrue(scene.WindowInputRegion!.Contains(new(.1, .5)), "Explicit geometry takes precedence over asset alpha.");
        view.IsVisible = false; Paint(scene);
        Assert.AreEqual(0, scene.WindowInputRegion!.Primitives.Count);
    }
    private sealed class Loader : IDrawingImageSourceLoader
    { public DrawingImage Load(ImageSource source) => Pixels(4, 2, (x, _) => (x < 2) == (source.Bytes![0] == 1) ? (byte)255 : (byte)0); }
}
