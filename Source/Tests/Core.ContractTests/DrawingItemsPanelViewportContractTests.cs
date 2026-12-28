using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingItemsPanelViewportContractTests
{
    private sealed class InvalidPanel : DrawingVirtualizingStackPanel
    {
        public override DrawingItemRange GetRealizationRange(DrawingItemsLayoutContext context)
            => new(context.ItemCount, 1);
    }
    private static DrawingDataTemplate Rows() => new(_ => new DrawingTextBlock { Height = 20, Theme = null });

    private sealed class CountingStack : DrawingStack
    {
        public int Measures { get; set; }
        protected override Size MeasureOverride(Size constraint)
        { Measures++; return base.MeasureOverride(constraint); }
    }

    [TestMethod]
    public void StableOrdinaryViewportDoesNotPublishOrRemeasureAndChildResizeStillUpdatesExtent()
    {
        var rows = new List<DrawingTextBlock>();
        var panel = new CountingStack { Spacing = 5 };
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsPanel = new DrawingItemsPanelTemplate(() => panel),
            ItemTemplate = new DrawingDataTemplate(_ =>
            {
                var row = new DrawingTextBlock { Height = 20, Theme = null };
                rows.Add(row); return row;
            }),
            ItemsSource = Enumerable.Range(0, 12).ToArray()
        };
        using var viewer = new DrawingScrollViewer { ItemExtent = 20, Overscan = 0, Items = items };
        viewer.Measure(100, 50); viewer.Arrange(new Rect(0, 0, 100, 50));
        viewer.UpdateLayout();
        panel.Measures = 0;
        var publications = 0;
        items.ViewportChanged += (_, _) => publications++;
        for (var pass = 0; pass < 8; pass++)
        {
            viewer.Measure(100, 50); viewer.Arrange(new Rect(0, 0, 100, 50));
            items.GetItemBounds(11);
            viewer.UpdateLayout();
        }
        Assert.AreEqual(0, publications);
        Assert.AreEqual(0, panel.Measures);
        // The factory can also create provisional containers retired during source initialization.
        var liveRow = (DrawingTextBlock)items.ItemContainers[0].TemplateRoot!;
        Assert.IsFalse(liveRow.IsDisposed);
        Assert.IsTrue(rows.Contains(liveRow));
        liveRow.Height = 40;
        viewer.Measure(100, 50); viewer.Arrange(new Rect(0, 0, 100, 50));
        Assert.IsTrue(panel.Measures > 0);
        Assert.AreEqual(315d, items.TotalExtent);
        Assert.AreEqual(45d, items.GetItemBounds(1).Top);
        Assert.AreEqual(1, publications);
    }

    [TestMethod]
    public void OrdinaryListBoxSelectionDoesNotRepublishViewportOrMeasureEveryRow()
    {
        var panel = new CountingStack();
        using var scene = new DrawingScene(null);
        using var list = new DrawingListBox
        {
            Height = 50, ItemsSource = Enumerable.Range(0, 12).ToArray(), ItemTemplate = Rows(),
            ItemsPanel = new DrawingItemsPanelTemplate(() => panel)
        };
        scene.Children.Add(list);
        using var theme = AntDesignStyles.Attach(scene);
        list.Measure(100, 50); list.Arrange(new Rect(0, 0, 100, 50)); list.UpdateLayout();
        var presenter = list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter");
        panel.Measures = 0;
        var publications = 0;
        presenter.Items!.ViewportChanged += (_, _) => publications++;
        list.SelectedIndex = 1; list.UpdateLayout();
        list.SelectedIndex = 2; list.UpdateLayout();
        Assert.AreEqual(0, publications);
        Assert.AreEqual(0, panel.Measures);
        Assert.IsTrue(((DrawingListBoxItem)presenter.Items.ItemContainers[2]).IsSelected);
        Assert.IsFalse(((DrawingListBoxItem)presenter.Items.ItemContainers[1]).IsSelected);
    }

    private static EventHandler MeasureOnInvalidation(DrawingScrollViewer viewer)
    {
        var measuring = false;
        return (_, _) =>
        {
            if (measuring) return;
            measuring = true;
            try { viewer.Measure(100, 50); viewer.Arrange(new Rect(0, 0, 100, 50)); }
            finally { measuring = false; }
        };
    }

    [TestMethod]
    public void ReentrantViewportMeasureDuringPanelMovesDoesNotReadThePreviousPanelIndex()
    {
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingStack { Spacing = 5 }),
            ItemTemplate = Rows(), ItemsSource = Enumerable.Range(0, 12).ToArray()
        };
        using var viewer = new DrawingScrollViewer { ItemExtent = 20, Overscan = 0, Items = items };
        viewer.Measure(100, 50); viewer.Arrange(new Rect(0, 0, 100, 50));
        var retained = items.ItemContainers[0];
        var handler = MeasureOnInvalidation(viewer);
        items.Invalidated += handler;
        try
        {
            items.ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel { Spacing = 5 });
            Assert.AreSame(retained, items.ItemContainers[0]);
            Assert.AreEqual(2, items.ItemContainers.Count);
            Assert.AreEqual(20d, items.GetItemBounds(0).Height);
            Assert.AreEqual(25d, items.GetItemBounds(1).Top);
            items.ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingStack { Spacing = 5 });
            Assert.AreEqual(12, items.ItemContainers.Count);
            Assert.AreEqual(295d, items.TotalExtent);
            items.ItemsPanel = null;
            Assert.IsTrue(items.IsVirtualizing);
            Assert.AreEqual(240d, items.TotalExtent);
            Assert.AreEqual(20d, items.GetItemBounds(1).Height);
        }
        finally { items.Invalidated -= handler; }
    }

    [TestMethod]
    public void ReentrantViewportMeasureDuringSourceReplacementKeepsHeightIndexesInSync()
    {
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel()),
            ItemTemplate = Rows(), ItemsSource = new[] { 0, 1, 2 }
        };
        using var viewer = new DrawingScrollViewer { ItemExtent = 20, Overscan = 0, Items = items };
        viewer.Measure(100, 50); viewer.Arrange(new Rect(0, 0, 100, 50));
        var handler = MeasureOnInvalidation(viewer);
        items.Invalidated += handler;
        try
        {
            foreach (var mode in new[] { 0, 1, 2 })
            {
                items.ItemsSource = new[] { 0, 1, 2 };
                viewer.ItemExtentProvider = mode == 1 ? index => index == 1 ? 30 : 20 : null;
                viewer.SparseItemExtents = mode == 2 ? new Dictionary<int, double> { [1] = 30 } : null;
                items.ItemsSource = Enumerable.Range(0, 12).ToArray();
                Assert.AreEqual(mode == 0 ? 240d : 250d, items.TotalExtent);
                Assert.AreEqual(20d, items.GetItemBounds(11).Height);
                items.ItemsSource = new[] { 0, 1 };
                Assert.AreEqual(mode == 0 ? 40d : 50d, items.TotalExtent);
                // Overrides must not refer to indexes removed from the source.
                viewer.SparseItemExtents = null;
                items.ItemsSource = Array.Empty<int>();
                Assert.AreEqual(0d, items.TotalExtent);
                Assert.AreEqual(0, items.ItemContainers.Count);
            }
        }
        finally { items.Invalidated -= handler; }
    }

    [TestMethod]
    public void IndexedVirtualStackSpacingParticipatesInRangeExtentBoundsAndRefresh()
    {
        DrawingVirtualizingStackPanel? panel = null;
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsPanel = new DrawingItemsPanelTemplate(() => panel = new DrawingVirtualizingStackPanel { Spacing = 5 }),
            ItemTemplate = Rows(), ItemsSource = Enumerable.Range(0, 100).ToArray()
        };
        items.SetViewport(50, 25, 10, 0);
        items.Arrange(new Rect(0, 0, 100, 25));
        Assert.IsTrue(items.IsVirtualizing);
        Assert.AreEqual(1495d, items.TotalExtent);
        Assert.AreEqual(3, items.RealizationStart);
        Assert.AreEqual(2, items.ItemContainers.Count);
        Assert.AreEqual(45d, items.GetItemOffset(3));
        Assert.AreEqual(-5d, items.ItemContainers[0].LayoutRect.Y);
        var retained = items.ItemContainers[1];
        items.SetViewport(60, 25, 10, 0);
        Assert.AreSame(retained, items.ItemContainers[0]);
        panel!.Spacing = 10;
        Assert.AreEqual(1990d, items.TotalExtent);
        Assert.AreEqual(3, items.RealizationStart);
        Assert.AreEqual(60d, items.GetItemBounds(3).Top);
        Assert.AreSame(items, items.ItemContainers[0].LogicalParent);
        Assert.AreSame(panel, items.ItemContainers[0].VisualParent);
    }

    [TestMethod]
    public void OrdinaryPanelMeasuresActualRowsAndSwitchingPreservesOverlappingContainers()
    {
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingStack { Spacing = 5 }),
            ItemTemplate = Rows(), ItemsSource = Enumerable.Range(0, 12).ToArray()
        };
        items.SetViewport(0, 50, 90, 0);
        items.Arrange(new Rect(0, 0, 100, 50));
        Assert.IsFalse(items.IsVirtualizing);
        Assert.AreEqual(12, items.ItemContainers.Count);
        Assert.AreEqual(295d, items.TotalExtent); // 12 * measured 20 + 11 gaps; not 12 * estimate 90.
        Assert.AreEqual(275d, items.GetItemBounds(11).Top);
        items.SetViewport(9999, 50, 90, 0);
        Assert.AreEqual(245d, items.VerticalOffset);
        items.SetViewport(0, 50, 20, 0);
        var retained = items.ItemContainers[0];
        var generated = retained.TemplateRoot;
        var previous = items.ItemsPanelRoot!;
        items.ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel { Spacing = 5 });
        Assert.IsTrue(previous.IsDisposed);
        Assert.IsTrue(items.IsVirtualizing);
        Assert.AreSame(retained, items.ItemContainers[0]);
        Assert.AreSame(generated, retained.TemplateRoot);
        Assert.AreEqual(2, items.ItemContainers.Count);
    }

    [TestMethod]
    public void VariableAndSparseIndexesRetainTheirMeaningWithPanelSpacing()
    {
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel { Spacing = 3 }),
            ItemTemplate = Rows(), ItemsSource = new[] { 0, 1, 2 }
        };
        items.SetVariableViewport(0, 20, index => index == 1 ? 30 : 10, 0);
        Assert.AreEqual(56d, items.TotalExtent);
        Assert.AreEqual(46d, items.GetItemBounds(2).Top);
        items.SetSparseViewport(0, 20, 10, new Dictionary<int, double> { [1] = 30 }, 0);
        Assert.AreEqual(56d, items.TotalExtent);
        Assert.AreEqual(46d, items.GetItemBounds(2).Top);
        items.SetViewport(0, 0, 10, 0);
        Assert.AreEqual(0, items.ItemContainers.Count);
    }

    [TestMethod]
    public void ListBoxScrollIntoViewUsesPanelBoundsAndDoesNotWithdrawSelection()
    {
        using var scene = new DrawingScene(null);
        using var list = new DrawingListBox
        {
            Height = 50, ItemExtent = 10, ItemsSource = Enumerable.Range(0, 100).ToArray(),
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel { Spacing = 5 })
        };
        scene.Children.Add(list);
        using var theme = AntDesignStyles.Attach(scene);
        list.Measure(200, 50); list.Arrange(new Rect(0, 0, 200, 50));
        list.SelectedIndex = 99; list.ScrollIntoView(99);
        var presenter = list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter");
        var last = presenter.Items!.GetItemBounds(99);
        Assert.AreEqual(1495d, last.Bottom); // 100 rows at 10px, separated by 99 gaps of 5px.
        Assert.IsTrue(presenter.ViewportHeight > 0 && presenter.ViewportHeight <= list.LayoutRect.Height);
        Assert.AreEqual(last.Bottom, presenter.VerticalOffset + presenter.ViewportHeight,
            "The last row must meet the actual viewport edge, independent of theme padding.");
        Assert.AreEqual(99, list.SelectedIndex);
        Assert.IsTrue(presenter.Items!.ItemContainers.OfType<DrawingListBoxItem>().Any(row => row.ItemIndex == 99 && row.IsSelected));
        list.ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingStack { Spacing = 2 });
        list.ScrollIntoView(99);
        Assert.AreEqual(99, list.SelectedIndex);
        Assert.IsFalse(presenter.Items.IsVirtualizing);
        Assert.AreEqual(100, presenter.Items.ItemContainers.Count);
    }

    [TestMethod]
    public void ExplicitViewportHeightStillAllowsNaturalWidthInAnUnboundedStackMeasure()
    {
        using var scene = new DrawingScene(null);
        using var list = new DrawingListBox
        {
            Height = 60, ItemsSource = new[] { 0, 1, 2 },
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Width = 80, Height = 20, Theme = null })
        };
        scene.Children.Add(list);
        using var theme = AntDesignStyles.Attach(scene);
        list.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.IsTrue(list.DesiredSize.Width >= 80);
        Assert.AreEqual(60d, list.DesiredSize.Height);
    }

    [TestMethod]
    public void InvalidGeometryIsRejectedAndRetiredPanelsNoLongerChangeTheViewport()
    {
        using var items = new DrawingVirtualizingItemsControl { ItemTemplate = Rows(), ItemsSource = new[] { 0, 1, 2 } };
        items.SetViewport(0, 20, 10, 0);
        var original = items.ItemContainers.ToArray();
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            items.ItemsPanel = new DrawingItemsPanelTemplate(() => new InvalidPanel()));
        CollectionAssert.AreEqual(original, items.ItemContainers.ToArray());
        items.ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel());
        var old = (DrawingVirtualizingStackPanel)items.ItemsPanelRoot!;
        items.ItemsPanel = null;
        Assert.IsTrue(old.IsDisposed);
        var offset = items.VerticalOffset;
        old.Spacing = 100; // No subscription remains on the retired panel.
        Assert.AreEqual(offset, items.VerticalOffset);
    }
}
