using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class ContentPresenterDecorationTests
{
    [TestMethod]
    [DataRow(BackgroundSizing.OuterBorderEdge, 3, true)]
    [DataRow(BackgroundSizing.InnerBorderEdge, 7, false)]
    [DataRow(BackgroundSizing.InnerBorderEdge, 15, true)]
    [DataRow(BackgroundSizing.CenterBorder, 3, false)]
    [DataRow(BackgroundSizing.CenterBorder, 7, true)]
    public void BackgroundSizingMatchesBorder(BackgroundSizing sizing, int at, bool filled)
    {
        using var presenter = new DrawingContentPresenter { Background = new SolidColorBrush(Colors.Red), BorderThickness = 10,
            BorderBrush = new SolidColorBrush(Colors.Transparent), BackgroundSizing = sizing };
        presenter.Arrange(new Rect(0, 0, 40, 40));
        var alpha = TestSnapshots.Capture(40, 40, ctx => presenter.Draw(ctx)).CopyRgba32Pixels()[(at * 40 + at) * 4 + 3];
        Assert.AreEqual(filled, alpha > 200, $"{sizing} at {at}: alpha {alpha}");
    }

    [TestMethod]
    public void BoxShadowPaintsOutsideThePresenter()
    {
        using var presenter = new DrawingContentPresenter { Background = new SolidColorBrush(Colors.White), ClipToBounds = false,
            BoxShadow = new DrawingBoxShadowCollection(new DrawingBoxShadow(8, 8, 0, color: Colors.Black)) };
        presenter.Arrange(new Rect(0, 0, 30, 30));
        Assert.IsTrue(presenter.LocalInkBounds is { } ink && ink.Right > 30 && ink.Bottom > 30, "Ink covers the shadow.");
        var pixels = TestSnapshots.Capture(60, 60, ctx => presenter.Draw(ctx)).CopyRgba32Pixels();
        Assert.IsTrue(pixels[(34 * 60 + 34) * 4 + 3] > 200, "The offset shadow is drawn beyond the presenter's bounds.");
        Assert.IsTrue(pixels[(52 * 60 + 52) * 4 + 3] < 10, "Nothing is drawn past the shadow.");
    }
}
