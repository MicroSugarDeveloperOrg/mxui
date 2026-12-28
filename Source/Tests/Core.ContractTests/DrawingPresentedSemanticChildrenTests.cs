using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingPresentedSemanticChildrenTests
{
    [TestCategory("Performance")]
    [TestMethod]
    public void PresentedGridEnumerationIsBoundedAndLogicalOffscreenQueriesStillWork()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 420, Height = 320 };
        grid.Columns.Add(new DrawingDataGridTextColumn { Header = "ID", Width = GridLength.Pixels(150), Binding = new DrawingDataGridValueAccessor<int, string>(value => value.ToString()) });
        grid.ItemsSource = Enumerable.Range(0, 20000).ToArray(); scene.Content = grid; scene.OnLoaded(); scene.Measure(420, 320); scene.Arrange(new Rect(0, 0, 420, 320)); scene.UpdateLayout();
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var owner = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.DataGrid);
        Assert.AreEqual(20000, owner.RowCount);
        Assert.IsTrue(bridge.GetNativeChildCount(owner.Id) >= 20000, "Full logical AT discovery remains available.");
        var count = bridge.GetPresentedChildCount(owner.Id); Assert.IsTrue(count > 0 && count < 100, $"Presented children: {count}");
        var offset = grid.Presenter!.VerticalOffset;
        var last = bridge.GetNativeChild(owner.Id, 19999); Assert.IsTrue(bridge.TryGetNode(last, out var virtualRow)); Assert.IsTrue(virtualRow.IsVirtual);
        Assert.AreEqual(-1, bridge.GetPresentedChildIndex(owner.Id, last)); Assert.AreEqual(offset, grid.Presenter.VerticalOffset);
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var repeat = 0; repeat < 1000; repeat++) for (var index = 0; index < count; index++)
        { var child = bridge.GetPresentedChild(owner.Id, index); Assert.IsTrue(child > 0); Assert.AreEqual(index, bridge.GetPresentedChildIndex(owner.Id, child)); }
        watch.Stop(); var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"Presented semantic lookup microbenchmark:20000 rows; children={count}; iterations=1000; elapsedMs={watch.Elapsed.TotalMilliseconds}; allocatedBytes={allocated}");
        Assert.IsLessThan(65536L, allocated, "Cached native enumeration should not allocate per child.");
        var cell = bridge.GetTableCell(owner.Id, 19999, 0); Assert.IsTrue(cell > 0); Assert.IsTrue(bridge.TryGetNode(cell, out var end)); Assert.AreEqual(19999, end.RowIndex);
        Assert.IsTrue(grid.Presenter.VerticalOffset > offset); Assert.IsTrue(bridge.GetPresentedChildCount(owner.Id) < 100);
        foreach (var y in new[] { 100d, 200d, 400d })
        {
            grid.Presenter.ScrollTo(0, y); scene.UpdateLayout();
            var rows = Enumerable.Range(0, bridge.GetPresentedChildCount(owner.Id)).Select(index => bridge.GetPresentedChild(owner.Id, index))
             .Select(id => { bridge.TryGetNode(id, out var node); return node; }).Where(node => node.Role == DrawingSemanticRole.Row).Select(node => node.RowIndex).ToArray();
            CollectionAssert.AreEqual(rows.OrderBy(index => index).ToArray(), rows, "Recycling order must not become native reading order.");
        }
        Assert.AreEqual(0, bridge.GetPresentedChild(owner.Id, -1)); Assert.AreEqual(0, bridge.GetPresentedChild(owner.Id, 100));
        bridge.SetRoot(null); Assert.AreEqual(0, bridge.GetPresentedChildCount(0)); Assert.AreEqual(-1, bridge.GetPresentedChildIndex(owner.Id, cell));
    }
}