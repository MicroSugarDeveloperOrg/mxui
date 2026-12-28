extern alias GalleryFeature;

using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using GalleryFeature::MicroSugar.Mxui.GallerySample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed partial class RenderSampleImageResourceTests
{
    [TestMethod]
    public void SharedLoaderRejectsOtherSources()
    {
        Assert.ThrowsExactly<NotSupportedException>(() =>
            RenderSampleImageResource.Loader.Load(ImageSource.FromAsset("other/image")));
    }

    [TestMethod]
    public void ImageDemoDisplaysItsMissingImageAndFallbackWithoutThrowing()
    {
        using var page = new RenderSampleImages();
        var examples = page.Children.OfType<DrawingSpace>()
            .SelectMany(row => row.Children)
            .OfType<DrawingImageView>()
            .Where(image => image.Source == AvatarImageExampleData.Missing)
            .ToArray();
        var missing = examples.Single(image => image.FallbackSource is null);
        var withFallback = examples.Single(image => image.FallbackSource is not null);

        missing.Measure(240, 160);
        withFallback.Measure(240, 160);

        Assert.AreEqual(DrawingImageLoadState.Failed, missing.LoadState);
        Assert.IsInstanceOfType<IOException>(missing.LoadError);
        Assert.AreEqual(DrawingImageLoadState.Ready, withFallback.LoadState);
        Assert.IsTrue(withFallback.IsUsingFallback);
    }

    [TestMethod]
    public void ImagePageLoadsBothStretchExamplesAfterJoiningItsScene()
    {
        using var page = new RenderSampleGalleryPage(7, _ => { });
        var images = DrawingTemplatedControl.EnumerateGeneratedTree(page)
            .OfType<DrawingImageView>()
            .Where(image => image.Source == RenderSampleImageResource.Source)
            .ToArray();
        Assert.AreEqual(2, images.Length);

        foreach (var image in images)
        {
            // The loader belongs to these pictures only. On the scene it would also be asked for every other picture.
            Assert.AreSame(RenderSampleImageResource.Loader, image.SourceLoader);
        }

        using var scene = new DrawingScene(null) { Content = page };
        foreach (var image in images)
        {
            image.Measure(240, 100);
            Assert.AreEqual(DrawingImageLoadState.Ready, image.LoadState);
        }
    }
}
