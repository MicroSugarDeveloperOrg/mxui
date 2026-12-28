using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

/// <summary>Visual and brush phase 1 on GDI+: DrawingVisualBrush paints a live element and follows its changes;
/// DrawingBrush paints vector content.</summary>
[TestClass]
public class GdiVisualBrushTests
{
    [TestMethod]
    public void VisualBrushShowsTheTargetAndFollowsItsChanges()
    {
        using var fixture = new AntDesignInputTests.InputRasterFixture(dpi: 1);
        var target = new DrawingBorder { Width = 40, Height = 40, Background = new SolidColorBrush(Colors.Red), HorizontalAlignment = HorizontalAlignment.Left };
        var user = new DrawingBorder { Width = 200, Height = 100, Background = new DrawingVisualBrush(target) { Stretch = ImageStretch.Fill }, HorizontalAlignment = HorizontalAlignment.Left };
        var stack = new DrawingStack(); stack.Children.Add(target); stack.Children.Add(user);
        fixture.Scene.Children.Add(stack);
        fixture.Paint();
        var pixel = fixture.Bitmap.GetPixel(100, 90);
        Assert.IsTrue(pixel.R > 200 && pixel.G < 60 && pixel.B < 60, $"The brush shows the red target: {pixel}");

        target.Background = new SolidColorBrush(Colors.Blue);
        fixture.Paint();
        pixel = fixture.Bitmap.GetPixel(100, 90);
        Assert.IsTrue(pixel.B > 200 && pixel.R < 60, $"A change inside the target repaints the users: {pixel}");
    }

    [TestMethod]
    public void DrawingBrushTilesVectorContent()
    {
        using var fixture = new AntDesignInputTests.InputRasterFixture(dpi: 1);
        var square = new GeometryDrawing(new DrawingGeometry(DrawingRoundedRectangle.GetPath(new Rect(0, 0, 10, 10), default)), new SolidColorBrush(Colors.Lime));
        // A 20x20 tile whose left half is the lime square: lime and empty stripes alternate every 10 px.
        var content = new DrawingGroup(square, new GeometryDrawing(new DrawingGeometry(DrawingRoundedRectangle.GetPath(new Rect(10, 0, 10, 10), default)), new SolidColorBrush(Colors.Transparent)));
        var user = new DrawingBorder
        {
            Width = 200, Height = 100, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Background = new DrawingBrush(content) { Stretch = ImageStretch.Fill, TileMode = DrawingTileMode.Tile, DestinationRect = new RelativeRect(0, 0, 20, 20, RelativeUnit.Absolute) },
        };
        fixture.Scene.Children.Add(user);
        fixture.Paint();
        var lime = fixture.Bitmap.GetPixel(45, 55); var gap = fixture.Bitmap.GetPixel(55, 55);
        Assert.IsTrue(lime.G > 200 && lime.R < 60, $"Tile column 2, left half: {lime}");
        Assert.IsFalse(gap.G > 200 && gap.R < 60, $"Tile column 2, right half is not lime: {gap}");
    }
}
