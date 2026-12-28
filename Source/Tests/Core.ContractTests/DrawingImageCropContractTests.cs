using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML CroppedBitmap as DrawingImageView.SourceRect.</summary>
[TestClass]
public class DrawingImageCropContractTests
{
    /// <summary>4x2 image: left half red, right half blue.</summary>
    private sealed class Halves : IDrawingImageSourceLoader
    {
        public DrawingImage Load(ImageSource source)
        {
            var pixels = new byte[4 * 2 * 4];
            for (var y = 0; y < 2; y++)
                for (var x = 0; x < 4; x++)
                {
                    var i = (y * 4 + x) * 4;
                    if (x < 2) { pixels[i] = 255; } else { pixels[i + 2] = 255; }
                    pixels[i + 3] = 255;
                }
            return DrawingImage.FromRgba32(4, 2, pixels);
        }
    }

    [TestMethod]
    public void TheCropIsMeasuredAndDrawn()
    {
        using var view = new DrawingImageView { Source = ImageSource.FromAsset("halves"), SourceLoader = new Halves(), Stretch = ImageStretch.Fill, SourceRect = new Rect(2, 0, 2, 2) };
        view.Measure(100, 100);
        Assert.AreEqual(new Size(2, 2), view.DesiredSize, "The crop is the natural size.");
        view.Arrange(new Rect(0, 0, 20, 20));
        var pixels = TestSnapshots.Capture(20, 20, ctx => view.Draw(ctx)).CopyRgba32Pixels();
        var center = (10 * 20 + 10) * 4;
        Assert.IsTrue(pixels[center + 2] > 200 && pixels[center] < 60, "Only the blue (right) half is shown.");

        view.SourceRect = null; view.Measure(100, 100);
        Assert.AreEqual(new Size(4, 2), view.DesiredSize);
        view.SourceRect = new Rect(10, 10, 5, 5); view.Measure(100, 100);
        Assert.AreEqual(new Size(4, 2), view.DesiredSize, "A crop outside the image shows the whole image.");
    }

    [TestMethod]
    public void SourceRectCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""<DrawingImageView xmlns="urn:mxui:drawing" Source="asset:logo" SourceRect="2,0,2,2" />""");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "SourceRectProperty");
    }
}
