using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingImageBrushTests
{
    private static DrawingImage Image(int width = 200, int height = 100)
        => DrawingImage.FromRgba32(width, height, new byte[width * height * 4]);

    [TestMethod]
    public void DefaultsUseTheWholeImageAndCover()
    {
        var image = Image();
        var brush = new DrawingImageBrush(image);

        Assert.AreSame(image, brush.Image);
        Assert.AreEqual(new Rect(0, 0, 200, 100), brush.Source);
        Assert.AreEqual(ImageStretch.UniformToFill, brush.Stretch);
        Assert.AreEqual(DrawingImageTileMode.None, brush.TileModeX);
        Assert.AreEqual(DrawingImageTileMode.None, brush.TileModeY);
        Assert.AreEqual(ImageSampling.Linear, brush.Sampling);
    }

    [TestMethod]
    public void SourceRegionAndStretchParticipateInEquality()
    {
        var image = Image();
        var source = new Rect(10, 20, 80, 40);
        var first = new DrawingImageBrush(image, source, ImageStretch.Uniform);
        var same = new DrawingImageBrush(image, source, ImageStretch.Uniform);

        Assert.AreEqual(first, same);
        Assert.AreEqual(first.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(first, new DrawingImageBrush(image, source, ImageStretch.Fill));
        Assert.AreNotEqual(first, new DrawingImageBrush(Image(), source, ImageStretch.Uniform));
        Assert.AreNotEqual(first, new DrawingImageBrush(
            image, source, ImageStretch.Uniform, DrawingImageTileMode.Repeat));
        Assert.AreNotEqual(first, new DrawingImageBrush(
            image, source, ImageStretch.Uniform,
            DrawingImageTileMode.None, DrawingImageTileMode.None, ImageSampling.Nearest));
    }

    [TestMethod]
    public void InvalidArgumentsReportPublicNamesInDeclarationOrder()
    {
        var image = Image();
        var imageError = Assert.ThrowsExactly<ArgumentNullException>(
            () => new DrawingImageBrush(null!));
        Assert.AreEqual("image", imageError.ParamName);
        var emptySourceError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new DrawingImageBrush(image, new Rect(0, 0, 0, 1)));
        Assert.AreEqual("source", emptySourceError.ParamName);
        var sourceError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new DrawingImageBrush(image, new Rect(190, 0, 20, 10)));
        Assert.AreEqual("source", sourceError.ParamName);
        var stretchError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new DrawingImageBrush(image, (ImageStretch)99));
        Assert.AreEqual("stretch", stretchError.ParamName);
        var tileModeXError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new DrawingImageBrush(image, ImageStretch.None, (DrawingImageTileMode)99));
        Assert.AreEqual("tileModeX", tileModeXError.ParamName);
        var tileModeYError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new DrawingImageBrush(image, ImageStretch.None,
                DrawingImageTileMode.None, (DrawingImageTileMode)99));
        Assert.AreEqual("tileModeY", tileModeYError.ParamName);
        var samplingError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new DrawingImageBrush(image, ImageStretch.None,
                DrawingImageTileMode.None, DrawingImageTileMode.None, (ImageSampling)99));
        Assert.AreEqual("sampling", samplingError.ParamName);

        var declarationOrderError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new DrawingImageBrush(
                image,
                new Rect(double.NaN, 0, 1, 1),
                (ImageStretch)99,
                (DrawingImageTileMode)99,
                (DrawingImageTileMode)99,
                (ImageSampling)99));
        Assert.AreEqual("source", declarationOrderError.ParamName);
    }

    [TestMethod]
    public void FillAndNoneResolveInAbsoluteBrushCoordinates()
    {
        var image = Image();
        var bounds = new Rect(10, 20, 400, 300);

        var fill = DrawingImageBrushProjection.Project(
            new DrawingImageBrush(image, ImageStretch.Fill), bounds);
        Assert.AreEqual(bounds, fill.Destination);

        var none = DrawingImageBrushProjection.Project(
            new DrawingImageBrush(image, ImageStretch.None), bounds);
        Assert.AreEqual(new Rect(110, 120, 200, 100), none.Destination);
    }

    [TestMethod]
    public void ContainAndCoverUseTheSelectedSourceRegionAspectRatio()
    {
        var image = Image();
        var source = new Rect(20, 10, 80, 40);
        var bounds = new Rect(10, 20, 400, 300);

        var contain = DrawingImageBrushProjection.Project(
            new DrawingImageBrush(image, source, ImageStretch.Uniform), bounds);
        Assert.AreEqual(source, contain.Source);
        Assert.AreEqual(new Rect(10, 70, 400, 200), contain.Destination);

        var cover = DrawingImageBrushProjection.Project(
            new DrawingImageBrush(image, source, ImageStretch.UniformToFill), bounds);
        Assert.AreEqual(new Rect(-90, 20, 600, 300), cover.Destination);
    }

    [TestMethod]
    public void EmptyBoundsSkipWhileInvalidBoundsThrow()
    {
        var brush = new DrawingImageBrush(Image());
        var empty = DrawingImageBrushProjection.Project(brush, new Rect(5, 6, 0, 20));

        Assert.IsTrue(empty.IsEmpty);
        Assert.AreEqual(Rect.Zero, empty.Destination);
        var negativeError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => DrawingImageBrushProjection.Project(brush, new Rect(0, 0, -1, 2)));
        Assert.AreEqual("bounds", negativeError.ParamName);
        var finiteError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => DrawingImageBrushProjection.Project(brush, new Rect(double.NaN, 0, 1, 2)));
        Assert.AreEqual("bounds", finiteError.ParamName);
        var brushError = Assert.ThrowsExactly<ArgumentNullException>(
            () => DrawingImageBrushProjection.Project(null!, Rect.Zero));
        Assert.AreEqual("brush", brushError.ParamName);
    }

    [TestMethod]
    public void ProjectionRejectsDerivedOverflowAndUnboundedTileRanges()
    {
        var cover = new DrawingImageBrush(Image(2, 1), ImageStretch.UniformToFill);
        var projectionError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            DrawingImageBrushProjection.Project(cover, new Rect(0, 0, 1, double.MaxValue)));
        Assert.AreEqual("bounds", projectionError.ParamName);

        var repeated = new DrawingImageBrush(
            Image(1, 1), ImageStretch.None,
            DrawingImageTileMode.Repeat, DrawingImageTileMode.Repeat);
        var indexError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            _ = DrawingImageBrushProjection.EnumerateTiles(
                repeated, new Rect(0, 0, 10_000_000_000d, 1));
        });
        Assert.AreEqual("bounds", indexError.ParamName);

        var budgetError = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = DrawingImageBrushProjection.EnumerateTiles(
                repeated, new Rect(0, 0, 300, 300));
        });
        StringAssert.Contains(budgetError.Message, "65536");

        var brushError = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = DrawingImageBrushProjection.EnumerateTiles(null!, Rect.Zero);
        });
        Assert.AreEqual("brush", brushError.ParamName);
    }

    [TestMethod]
    public void RepeatEnumeratesEveryIntersectingTileFromTheCenteredAnchor()
    {
        var brush = new DrawingImageBrush(
            Image(20, 10), ImageStretch.None,
            DrawingImageTileMode.Repeat, DrawingImageTileMode.Repeat);
        var tiles = DrawingImageBrushProjection.EnumerateTiles(brush, new Rect(0, 0, 50, 25)).ToArray();

        Assert.AreEqual(9, tiles.Length);
        Assert.AreEqual(new Rect(-5, -2.5, 20, 10), tiles[0].Destination);
        Assert.AreEqual(new Rect(15, 7.5, 20, 10), tiles[4].Destination);
        Assert.AreEqual(new Rect(35, 17.5, 20, 10), tiles[8].Destination);
        Assert.IsFalse(tiles.Any(tile => tile.FlipX || tile.FlipY));
    }

    [TestMethod]
    public void MirrorUsesStableParityForNegativeAndPositiveTileIndices()
    {
        var brush = new DrawingImageBrush(
            Image(20, 10), ImageStretch.None,
            DrawingImageTileMode.Mirror, DrawingImageTileMode.Mirror);
        var tiles = DrawingImageBrushProjection.EnumerateTiles(brush, new Rect(0, 0, 50, 25)).ToArray();

        Assert.IsTrue(tiles[0].FlipX, "X index -1 must be mirrored.");
        Assert.IsTrue(tiles[0].FlipY, "Y index -1 must be mirrored.");
        Assert.IsFalse(tiles[4].FlipX);
        Assert.IsFalse(tiles[4].FlipY);
        Assert.IsTrue(tiles[8].FlipX, "X index +1 must be mirrored.");
        Assert.IsTrue(tiles[8].FlipY, "Y index +1 must be mirrored.");
    }

    [TestMethod]
    public void NoneDoesNotReplicateAnOverflowingCoverTile()
    {
        var brush = new DrawingImageBrush(Image(), ImageStretch.UniformToFill);
        var tiles = DrawingImageBrushProjection.EnumerateTiles(brush, new Rect(10, 20, 400, 300)).ToArray();

        Assert.AreEqual(1, tiles.Length);
        Assert.AreEqual(new Rect(-90, 20, 600, 300), tiles[0].Destination);
    }
}
