using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class VirtualizingStackPanelSnapPointsTests
{
    private static (DrawingScrollViewer Viewer, DrawingVirtualizingItemsControl Items, DrawingVirtualizingStackPanel Panel) Create(ObservableCollection<int> source, double spacing = 0)
    {
        var items = new DrawingVirtualizingItemsControl { ItemsSource = source, ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel { Spacing = spacing }) };
        var viewer = new DrawingScrollViewer { Items = items, ItemExtent = 40, IsReducedMotionPreferred = true };
        viewer.Arrange(new Rect(0, 0, 300, 100)); viewer.UpdateLayout();
        return (viewer, items, (DrawingVirtualizingStackPanel)items.ItemsPanelRoot!);
    }

    [TestMethod]
    public void PanelReportsEveryItemsEdgeIncludingUnrealizedItems()
    {
        var (viewer, items, panel) = Create(new ObservableCollection<int>(Enumerable.Range(0, 1000)), spacing: 10);
        using var _ = viewer; using var __ = items;
        Assert.IsTrue(items.ItemContainers.Count < 20, "Fixture: the list is virtualized.");
        var near = panel.GetIrregularSnapPoints(Orientation.Vertical, SnapPointsAlignment.Near);
        Assert.AreEqual(1000, near.Count);
        Assert.AreEqual(0d, near[0]); Assert.AreEqual(50d, near[1]); Assert.AreEqual(999 * 50d, near[^1], "Item extent plus spacing.");
        Assert.AreEqual(20d, panel.GetIrregularSnapPoints(Orientation.Vertical, SnapPointsAlignment.Center)[0]);
        Assert.AreEqual(90d, panel.GetIrregularSnapPoints(Orientation.Vertical, SnapPointsAlignment.Far)[1]);
        Assert.AreEqual(0, panel.GetIrregularSnapPoints(Orientation.Horizontal, SnapPointsAlignment.Near).Count, "A vertical panel has no horizontal points.");
        Assert.AreEqual(50d, panel.GetRegularSnapPoints(Orientation.Vertical, SnapPointsAlignment.Near, out var offset)); Assert.AreEqual(0d, offset);
    }

    [TestMethod]
    public void MandatorySnappingRestsAVirtualizedListOnItemEdges()
    {
        var items = new DrawingVirtualizingItemsControl { ItemsSource = Enumerable.Range(0, 1000).ToArray(), ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel()) };
        var viewer = new DrawingScrollViewer { Items = items, ItemExtent = 40, IsReducedMotionPreferred = true, VerticalSnapPointsType = SnapPointsType.Mandatory };
        using var scene = new DrawingScene(null); scene.Children.Add(viewer);
        scene.Arrange(new Rect(0, 0, 300, 100)); viewer.Arrange(new Rect(0, 0, 300, 100)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.UpdateLayout();
        scene.OnPointerWheelChanged(new(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = 50, Y = 40, DeltaY = -150 });
        scene.UpdateLayout();
        Assert.IsTrue(viewer.VerticalOffset > 0, "The wheel scrolled.");
        Assert.AreEqual(0d, viewer.VerticalOffset % 40, 0.001, $"Rests on an item edge, at {viewer.VerticalOffset}.");
    }

    [TestMethod]
    public void ItemChangesRaiseVerticalSnapPointsChanged()
    {
        var source = new ObservableCollection<int>(Enumerable.Range(0, 10));
        var (viewer, items, panel) = Create(source);
        using var _ = viewer; using var __ = items;
        var changed = 0; panel.VerticalSnapPointsChanged += (_, _) => changed++;
        viewer.UpdateLayout(); Assert.AreEqual(0, changed, "An unchanged layout raises nothing.");
        source.Add(10); viewer.UpdateLayout();
        Assert.AreEqual(1, changed);
    }
}
