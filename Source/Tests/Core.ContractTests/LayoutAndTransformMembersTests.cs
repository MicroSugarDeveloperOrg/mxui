using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class LayoutAndTransformMembersTests
{
    [TestMethod]
    public void RotateTransformTurnsAroundItsCenter()
    {
        var rotate = new RotateTransform { Angle = 90, CenterX = 50, CenterY = 50 };
        var point = rotate.Value.TransformPoint(new Point(100, 50));
        Assert.AreEqual(50d, point.X, 1e-9); Assert.AreEqual(100d, point.Y, 1e-9);
        Assert.AreEqual(new Point(50, 50), rotate.Value.TransformPoint(new Point(50, 50)), "The center stays put.");
        var changed = 0; rotate.Changed += (_, _) => changed++; rotate.CenterX = 0;
        Assert.AreEqual(1, changed, "Moving the center notifies the element.");
    }

    [TestMethod]
    public void UniformGridSpacingSeparatesEqualCells()
    {
        var grid = new DrawingUniformGrid { Columns = 3, ColumnSpacing = 10, RowSpacing = 4 };
        var cells = Enumerable.Range(0, 6).Select(_ => new DrawingBorder()).ToArray();
        foreach (var cell in cells) grid.Children.Add(cell);
        grid.Measure(320, 104); grid.Arrange(new Rect(0, 0, 320, 104));
        Assert.AreEqual(new Rect(0, 0, 100, 50), cells[0].LayoutRect);
        Assert.AreEqual(new Rect(110, 0, 100, 50), cells[1].LayoutRect);
        Assert.AreEqual(new Rect(220, 54, 100, 50), cells[5].LayoutRect);
        var sized = new DrawingUniformGrid { Columns = 2, ColumnSpacing = 8 };
        sized.Children.Add(new DrawingBorder { Width = 30, Height = 20 }); sized.Children.Add(new DrawingBorder { Width = 30, Height = 20 });
        sized.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(new Size(68, 20), sized.DesiredSize, "Desired size includes the gaps.");
    }
}

[TestClass]
public sealed class RotateTransformCenterXamlTests
{
    [TestMethod]
    public void RotateTransformCenterCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing"><DrawingBorder Width="40" Height="40"><DrawingBorder.Clip>
              <EllipseGeometry Rect="0,0,40,40"><EllipseGeometry.Transform><RotateTransform Angle="45" CenterX="20" CenterY="10" /></EllipseGeometry.Transform></EllipseGeometry>
            </DrawingBorder.Clip></DrawingBorder></DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "CenterX = 20");
        StringAssert.Contains(result.Generated, "CenterY = 10");
    }
}
