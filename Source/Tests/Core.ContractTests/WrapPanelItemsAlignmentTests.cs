using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WrapPanelItemsAlignmentTests
{
    private static (DrawingWrapPanel Panel, DrawingBorder[] Items) Create(Orientation orientation, int count)
    {
        var panel = new DrawingWrapPanel { Orientation = orientation, ItemSpacing = 10 };
        var items = Enumerable.Range(0, count).Select(_ => new DrawingBorder { Width = 50, Height = 50 }).ToArray();
        foreach (var item in items) panel.Children.Add(item);
        return (panel, items);
    }

    [TestMethod, DataRow(WrapPanelItemsAlignment.Start, 0), DataRow(WrapPanelItemsAlignment.Center, 25), DataRow(WrapPanelItemsAlignment.End, 50)]
    public void EachLineIsAlignedOnItsOwn(WrapPanelItemsAlignment alignment, double firstLineShift)
    {
        // Line 1: 3 items = 170 of 220 (50 spare); line 2: 1 item = 50 (170 spare).
        var (panel, items) = Create(Orientation.Horizontal, 4); panel.ItemsAlignment = alignment;
        panel.Measure(220, 200); panel.Arrange(new Rect(0, 0, 220, 200));
        Assert.AreEqual(firstLineShift, items[0].LayoutRect.X, 0.001);
        Assert.AreEqual(firstLineShift + 60, items[1].LayoutRect.X, 0.001, "Spacing is kept.");
        Assert.AreEqual(firstLineShift / 50 * 170, items[3].LayoutRect.X, 0.001, "The second line uses its own spare space.");
        Assert.AreEqual(50d, items[3].LayoutRect.Y);
    }

    [TestMethod]
    public void VerticalLinesAlignAlongTheirHeight()
    {
        var (panel, items) = Create(Orientation.Vertical, 2); panel.ItemsAlignment = WrapPanelItemsAlignment.End;
        panel.Measure(100, 200); panel.Arrange(new Rect(0, 0, 100, 200));
        Assert.AreEqual(90d, items[0].LayoutRect.Y, 0.001, "200 - (50 + 10 + 50) = 90 spare.");
        Assert.AreEqual(150d, items[1].LayoutRect.Y, 0.001);
    }
}
