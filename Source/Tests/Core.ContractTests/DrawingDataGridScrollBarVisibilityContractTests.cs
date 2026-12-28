using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML DataGrid Horizontal/VerticalScrollBarVisibility layered on the auto-hiding bar chrome.</summary>
[TestClass]
public class DrawingDataGridScrollBarVisibilityContractTests
{
    private static ObservableCollection<Row> Rows(int count) => new(Enumerable.Range(0, count).Select(i => new Row { Name = "R" + i, Amount = i }));
    private static DrawingScrollBar Bar(Mounted mounted, string name) => mounted.Grid.TemplateNameScope!.Get<DrawingScrollBar>(name);

    [TestMethod]
    public void AutoKeepsTheExistingAutoHidingBarsAndVisibleTurnsAutoHideOff()
    {
        using var mounted = new Mounted(Rows(200), columns: 8); var grid = mounted.Grid; grid.UpdateLayout();
        var vertical = Bar(mounted, "PART_VerticalScrollBar");
        Assert.IsTrue(grid.IsVerticalScrollBarVisible); Assert.IsTrue(vertical.IsVisible);
        Assert.IsTrue(vertical.AutoHide, "Auto leaves the theme's auto-hide in place.");

        grid.VerticalScrollBarVisibility = ScrollBarVisibility.Visible; grid.UpdateLayout();
        Assert.IsFalse(vertical.AutoHide, "Visible keeps the bar shown.");
        grid.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; grid.UpdateLayout();
        Assert.IsTrue(vertical.AutoHide, "Leaving Visible restores the theme value.");
    }

    [TestMethod]
    public void HiddenRemovesTheBarButKeepsScrolling()
    {
        using var mounted = new Mounted(Rows(200), columns: 2); var grid = mounted.Grid;
        var width = mounted.Part.LayoutRect.Width;
        grid.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden; grid.UpdateLayout();
        Assert.IsFalse(grid.IsVerticalScrollBarVisible); Assert.IsFalse(Bar(mounted, "PART_VerticalScrollBar").IsVisible);
        Assert.IsTrue(mounted.Part.LayoutRect.Width > width, "The body takes the bar's column.");
        Assert.IsTrue(grid.CanScrollVertical, "Hidden keeps scrolling.");
        grid.ScrollIntoView(150, 0); grid.UpdateLayout();
        Assert.IsTrue(mounted.Part.VerticalOffset > 0);
    }

    [TestMethod]
    public void DisabledPinsTheAxisAtZeroForProgrammaticScrolling()
    {
        using var mounted = new Mounted(Rows(200), columns: 8); var grid = mounted.Grid; var part = mounted.Part;
        grid.UpdateLayout();
        grid.ScrollIntoView(150, 7); grid.UpdateLayout();
        Assert.IsTrue(part.VerticalOffset > 0 && part.HorizontalOffset > 0);

        grid.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled; grid.UpdateLayout();
        Assert.AreEqual(0d, part.VerticalOffset, "Disabling resets the axis.");
        Assert.IsFalse(grid.CanScrollVertical); Assert.IsFalse(grid.IsVerticalScrollBarVisible);
        grid.ScrollIntoView(180, 7); grid.UpdateLayout();
        Assert.AreEqual(0d, part.VerticalOffset, "Programmatic scrolling cannot move a disabled axis.");
        Assert.IsTrue(part.HorizontalOffset > 0, "The other axis is unaffected.");

        grid.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; grid.UpdateLayout();
        Assert.IsTrue(grid.CanScrollVertical);
    }
}
