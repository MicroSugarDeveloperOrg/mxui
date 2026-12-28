using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard RenderOptions.BitmapInterpolationMode: inherited image sampling and the HighQuality level.</summary>
public partial class DrawingImageViewTests
{
    [TestMethod]
    public void InheritedBitmapInterpolationModeAppliesUnlessTheViewHasItsOwnSampling()
    {
        var loader = new Loader(4, 2);
        var parent = new DrawingStack();
        DrawingRenderOptions.SetBitmapInterpolationMode(parent, ImageSampling.Nearest);
        using var view = new DrawingImageView { SourceLoader = loader, Source = ImageSource.FromBytes(new byte[] { 1 }) };
        parent.Children.Add(view);
        view.Measure(100, 100); view.Arrange(new Rect(0, 0, 8, 8));
        var context = new SampledContext(); view.Draw(context);
        Assert.AreEqual(ImageSampling.Nearest, context.Sampling, "The ancestor's RenderOptions apply.");
        view.Sampling = ImageSampling.HighQuality;
        context = new SampledContext(); view.Draw(context);
        Assert.AreEqual(ImageSampling.HighQuality, context.Sampling, "The view's own Sampling wins.");
    }

    [TestMethod]
    public void HighQualitySmoothsWhereNearestKeepsHardPixels()
    {
        byte Middle(ImageSampling sampling)
        {
            var image = DrawingImage.FromRgba32(2, 1, new byte[] { 0, 0, 0, 255, 255, 255, 255, 255 });
            // Use a uniform 4x scale. The extreme asymmetric 50x case remains in SkiaRender.Tests.
            var pixels = TestSnapshots.Capture(8, 4, ctx => ((IImageSamplingDrawingContext)ctx).DrawImage(
                image, new Rect(0, 0, 2, 1), new Rect(0, 0, 8, 4), sampling)).CopyRgba32Pixels();
            return pixels[(2 * 8 + 3) * 4];
        }
        Assert.IsTrue(Middle(ImageSampling.Nearest) is 0 or 255, "Nearest keeps hard source pixels.");
        var smooth = Middle(ImageSampling.HighQuality);
        Assert.IsTrue(smooth is > 20 and < 235, $"HighQuality blends across the edge ({smooth}).");
    }
}
