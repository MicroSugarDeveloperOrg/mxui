using Point = MicroSugar.Mxui.Point;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;

namespace WinForms.Render.Tests;

[TestClass]
public sealed class WindowShapeRegionTests
{
    [TestMethod]
    public void OverlappingPrimitivesAreUnionRatherThanExclusiveOr()
    {
        var shape = new WindowShape(new WindowShapeRectangle(new Rect(0, 0, .8, .8)),
            new WindowShapeEllipse(new Point(.5, .5), .5, .5),
            new WindowShapePolygon(new Point(.4, .4), new Point(.7, .4), new Point(.7, 1)));
#pragma warning disable CS0436 // Type conflicts with imported type
        using var region = WindowShapeRegion.Build(shape, 400, 300);
#pragma warning restore CS0436 // Type conflicts with imported type
        Assert.IsTrue(region.IsVisible(200, 150));
        Assert.IsTrue(region.IsVisible(250, 210));
        Assert.IsFalse(region.IsVisible(399, 299));
        region.Translate(8, 31); Assert.IsTrue(region.IsVisible(208, 181));
    }
}
