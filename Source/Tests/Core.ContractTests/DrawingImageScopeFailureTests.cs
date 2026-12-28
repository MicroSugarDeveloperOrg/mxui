using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingImageViewTests
{
    [TestMethod]
    public void FailingImageStateSubscriberDoesNotPreventOtherHostImagesFromChangingLoader()
    {
        using var scene = new DrawingScene(null) { ImageSourceLoader = new Loader(2, 3) };
        using var first = new DrawingImageView { Source = ImageSource.FromAsset("one") };
        using var second = new DrawingImageView { Source = ImageSource.FromAsset("two") };
        scene.Children.Add(first); scene.Children.Add(second); first.Measure(100, 100); second.Measure(100, 100);
        EventHandler failing = (_, _) => throw new InvalidOperationException("load state"); first.LoadStateChanged += failing;
        Assert.Throws<Exception>(() => scene.ImageSourceLoader = new Loader(4, 5));
        first.LoadStateChanged -= failing;
        Assert.AreEqual(DrawingImageLoadState.Empty, first.LoadState); Assert.AreEqual(DrawingImageLoadState.Empty, second.LoadState);
        first.Measure(100, 100); second.Measure(100, 100);
        Assert.AreEqual(new Size(4, 5), first.DesiredSize); Assert.AreEqual(new Size(4, 5), second.DesiredSize);
    }
    [TestMethod]
    public void ImageDisposeClearsPixelsAndBaseLifecycleAfterStateCallbackFailure()
    {
        using var scene = new DrawingScene(null) { ImageSourceLoader = new Loader(2, 3) };
        var image = new DrawingImageView { Source = ImageSource.FromAsset("one") }; scene.Children.Add(image); image.Measure(100, 100);
        image.LoadStateChanged += (_, _) => throw new InvalidOperationException("load state");
        Assert.Throws<Exception>(image.Dispose); Assert.IsTrue(image.IsDisposed); Assert.IsNull(image.VisualParent);
        Assert.AreEqual(DrawingImageLoadState.Empty, image.LoadState);
        scene.ImageSourceLoader = new Loader(4, 5); image.Dispose();
    }
}
