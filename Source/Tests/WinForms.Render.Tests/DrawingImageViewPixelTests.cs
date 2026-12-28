using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class DrawingImageViewPixelTests
{
    [TestMethod]
    public void SharedImageSourceDrawsAndClipsOnNativeWinFormsSession()
    {
        using var target = new Bitmap(12, 12);
        using var graphics = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(12, 12), 12, 12, 1, 1), () => { });
        using var view = new DrawingImageView
        {
            Source = ImageSource.FromBytes(new byte[] { 1 }),
            SourceLoader = new Pixels(),
            Width = 6, Height = 6,
            Stretch = ImageStretch.Fill,
            Sampling = ImageSampling.Nearest
        };
        view.Arrange(new Rect(0, 0, 6, 6));
        view.Draw(session.Context);
        Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), target.GetPixel(1, 1).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Lime.ToArgb(), target.GetPixel(4, 1).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Blue.ToArgb(), target.GetPixel(1, 4).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Yellow.ToArgb(), target.GetPixel(4, 4).ToArgb());
        Assert.AreEqual(0, target.GetPixel(8, 8).A);
    }

    private sealed class Pixels : IDrawingImageSourceLoader
    {
        public DrawingImage Load(ImageSource source) => DrawingImage.FromRgba32(2, 2,
        [
            255, 0, 0, 255, 0, 255, 0, 255,
            0, 0, 255, 255, 255, 255, 0, 255
        ]);
    }
}
