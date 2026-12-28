using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingSpatialScrollOptimizationTests
{
    private sealed class RecordingSpatial : DrawingControl, IDrawingSpatialViewport
    {
        public double ContentHeight = 50000;
        public Size Extent => new(160, ContentHeight);
        public Rect Viewport { get; private set; }
        public readonly List<Rect> Requests = new();
        public void SetViewport(Rect viewport) { Viewport = viewport; Requests.Add(viewport); }
        protected override Size MeasureOverride(Size constraint) => constraint;
    }

    [TestMethod]
    public void ShrinkingSpatialContentRetiresTheOldRequestedOffset()
    {
        using var content = new RecordingSpatial();
        using var viewer = new DrawingScrollViewer { Content = content, Height = 100 };
        viewer.Measure(160, 100); viewer.Arrange(new(0, 0, 160, 100)); viewer.UpdateLayout();
        viewer.ScrollTo(49900);
        content.ContentHeight = 1000; content.InvalidateMeasure(); viewer.UpdateLayout();
        Assert.AreEqual(900d, viewer.VerticalOffset);
        content.Requests.Clear();
        content.InvalidateMeasure(); viewer.UpdateLayout();
        Assert.IsTrue(content.Requests.Count > 0);
        Assert.IsTrue(content.Requests.All(rect => rect.Y <= 900),
            "A subsequent layout must not revisit the retired source's offset and recycle the live window again.");
        content.ContentHeight = 50000; content.InvalidateMeasure(); viewer.UpdateLayout();
        Assert.AreEqual(900d, viewer.VerticalOffset, "Growing a replacement source must not resurrect the old scroll request.");
    }

    private sealed class CountedSpatial : DrawingSpatialItemsControl
    {
        public int Measures;
        protected override Size MeasureOverride(Size constraint) { Measures++; return base.MeasureOverride(constraint); }
    }
    private sealed class CountedVirtual : DrawingVirtualizingItemsControl
    {
        public int Measures;
        protected override Size MeasureOverride(Size constraint) { Measures++; return base.MeasureOverride(constraint); }
    }
    private sealed class CountedStack : DrawingStack
    {
        public int Measures, Arranges;
        protected override Size MeasureOverride(Size constraint) { Measures++; return base.MeasureOverride(constraint); }
        protected override void ArrangeOverride(Size size) { Arranges++; base.ArrangeOverride(size); }
    }
    [TestMethod]
    [DataRow(DrawingSpatialLayout.UniformGrid)]
    [DataRow(DrawingSpatialLayout.Horizontal)]
    [DataRow(DrawingSpatialLayout.Wrap)]
    [DataRow(DrawingSpatialLayout.Vertical)]
    public void CrossingRealizationWindowsMeasuresInsideTheViewportNotThePage(DrawingSpatialLayout layout)
    {
        var vertical = layout == DrawingSpatialLayout.Vertical;
        using var page = new CountedStack();
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 70 };
        using var spatial = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 10000).ToArray(),
            Layout = layout, Columns = 100, ItemWidth = 40, ItemHeight = 30, ItemTemplate = new DrawingDataTemplate(item => new DrawingTextBlock { Text = item!.ToString() }) };
        using var items = new DrawingVirtualizingItemsControl { ItemsSource = Enumerable.Range(0, 10000).ToArray(),
            AutoEstimateItemExtent = true, ItemTemplate = new DrawingDataTemplate(item => new DrawingTextBlock { Text = item!.ToString(), Height = 30 }) };
        if (vertical) viewer.Items = items; else viewer.Content = spatial;
        page.Children.Add(viewer); page.Measure(160, 300); page.Arrange(new Rect(0, 0, 160, 300)); page.UpdateLayout();
        var measures = page.Measures; var arranges = page.Arranges;
        for (var i = 1; i <= 12; i++)
        {
            if (layout == DrawingSpatialLayout.Horizontal) viewer.ScrollTo(i * 40, 0); else viewer.ScrollTo(i * 40);
            page.UpdateLayout();
        }
        Assert.AreEqual(measures, page.Measures, "New rows must not remeasure unrelated ancestor page layout.");
        Assert.AreEqual(arranges, page.Arranges, "The viewport must arrange its new children without rearranging the page.");
        Assert.IsTrue(layout == DrawingSpatialLayout.Horizontal ? viewer.HorizontalOffset > 0 : viewer.VerticalOffset > 0);
        if (vertical) Assert.IsTrue(items.RealizationStart > 0); else Assert.IsTrue(spatial.RealizationIndexes[0] > 0);
        viewer.Height = 90; page.UpdateLayout(); Assert.IsTrue(page.Measures > measures, "Host geometry changes still propagate.");
    }
    [TestMethod]
    public void AutoSizedScrollHostStillPropagatesAChildSizeChange()
    {
        using var page = new CountedStack(); using var viewer = new DrawingScrollViewer();
        using var content = new DrawingPanel { Height = 40 }; viewer.Content = content; page.Children.Add(viewer);
        page.Measure(160, 300); page.Arrange(new Rect(0, 0, 160, 300)); page.UpdateLayout(); var before = page.Measures;
        content.Height = 80; page.UpdateLayout();
        Assert.IsTrue(page.Measures > before); Assert.AreEqual(80d, viewer.DesiredSize.Height);
    }
    [TestMethod]
    public void LocalMeasurementStillRefreshesExtentClampingAndHitGeometry()
    {
        using var page = new CountedStack(); using var viewer = new DrawingScrollViewer { Height = 70 };
        using var content = new DrawingPanel { Height = 500 }; viewer.Content = content; page.Children.Add(viewer);
        page.Measure(160, 300); page.Arrange(new Rect(0, 0, 160, 300)); page.UpdateLayout(); viewer.ScrollTo(400);
        var before = page.Measures; content.Height = 100; page.UpdateLayout();
        Assert.AreEqual(before, page.Measures); Assert.AreEqual(100d, viewer.ExtentHeight);
        Assert.AreEqual(30d, viewer.VerticalOffset); Assert.AreEqual(-30d, content.LayoutRect.Y);
    }
    [TestMethod]
    [DataRow(DrawingSpatialLayout.UniformGrid)]
    [DataRow(DrawingSpatialLayout.Horizontal)]
    [DataRow(DrawingSpatialLayout.Wrap)]
    public void PixelScrollWithinTheSameWindowNeverRemeasuresOrCreatesTemplates(DrawingSpatialLayout layout)
    {
        var created = 0;
        using var items = new CountedSpatial { ItemsSource = Enumerable.Range(0, 100000).ToArray(), Layout = layout,
            Columns = 100, ItemWidth = 40, ItemHeight = 30, Overscan = 0,
            ItemTemplate = new DrawingDataTemplate(item => { created++; return new DrawingTextBlock { Text = "Cell " + item }; }) };
        items.SetViewport(new Rect(1, 1, 100, 70)); items.Measure(100, 70); items.Arrange(new Rect(0, 0, 100, 70));
        var count = created; var measures = items.Measures; var retained = items.ItemContainers.ToArray();
        for (var i = 2; i < 10; i++)
        {
            items.SetViewport(new Rect(i, i, 100, 70)); items.Measure(100, 70); items.Arrange(new Rect(0, 0, 100, 70));
        }
        Assert.AreEqual(count, created); Assert.AreEqual(measures, items.Measures);
        CollectionAssert.AreEqual(retained, items.ItemContainers.ToArray());
        items.ItemWidth = 50; items.Measure(100, 70);
        Assert.IsTrue(items.Measures > measures, "A real geometry change must still measure.");
    }
    [TestMethod]
    public void SparseOverlapKeepsContainerOrderAndOnlyBuildsEnteringCells()
    {
        var created = 0;
        using var items = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 100000).ToArray(),
            ItemTemplate = new DrawingDataTemplate(item => { created++; return new DrawingTextBlock { Text = item!.ToString() }; }) };
        items.SetRealizationIndexes(new[] { 0, 1, 10, 11, 20, 21 });
        var retained = items.ItemContainers.Where(c => (int)c.Item! % 10 == 1).ToArray();
        items.SetRealizationIndexes(new[] { 1, 2, 11, 12, 21, 22 });
        Assert.AreEqual(9, created);
        CollectionAssert.AreEqual(retained, items.ItemContainers.Where(c => (int)c.Item! % 10 == 1).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2, 11, 12, 21, 22 }, items.ItemContainers.Select(c => (int)c.Item!).ToArray());
    }
    [TestMethod]
    public void ReusableTemplateRetainsTreeResetsAndRebindsWithoutAnotherFactoryCall()
    {
        var created = 0; var reset = 0;
        var template = new DrawingRecyclingDataTemplate(item => { created++; return new DrawingButton { Content = item }; },
            (root, item) => ((DrawingButton)root).Content = item, root => { reset++; ((DrawingButton)root).Content = null; });
        using var items = new DrawingSpatialItemsControl { ContainerRecycleLimit = 2, ItemsSource = new[] { "A", "B", "C", "D" }, ItemTemplate = template };
        items.SetRealizationIndexes(new[] { 0 });
        var first = items.ItemContainers[0]; var root = first.TemplateRoot;
        items.SetRealizationIndexes(new[] { 1 });
        Assert.IsFalse(root!.IsDisposed); Assert.IsNull(first.Item); Assert.IsNull(((DrawingButton)root).Content);
        items.SetRealizationIndexes(new[] { 2 });
        Assert.AreSame(first, items.ItemContainers[0]); Assert.AreSame(root, first.TemplateRoot);
        Assert.AreEqual("C", ((DrawingButton)root).Content); Assert.AreEqual(2, created); Assert.AreEqual(2, reset);
        items.ContainerRecycleLimit = 0; items.Dispose(); Assert.IsTrue(root.IsDisposed);
    }
    [TestMethod]
    public void FailedIncomingFactoryPreservesTheOldVisibleTree()
    {
        using var items = new DrawingSpatialItemsControl { ItemsSource = new[] { 0, 1 },
            ItemTemplate = new DrawingDataTemplate(item => (int)item! == 1 ? throw new InvalidOperationException("factory") : new DrawingTextBlock()) };
        items.SetRealizationIndexes(new[] { 0 }); var old = items.ItemContainers[0];
        Assert.ThrowsExactly<InvalidOperationException>(() => items.SetRealizationIndexes(new[] { 1 }));
        Assert.AreSame(old, items.ItemContainers[0]); Assert.IsFalse(old.IsDisposed);
    }
    [TestMethod]
    public void VerticalPixelScrollReusesMeasurementIncludingMeasuredExtentEstimates()
    {
        using var items = new CountedVirtual { ItemsSource = Enumerable.Range(0, 10000).ToArray(), AutoEstimateItemExtent = true,
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Height = 30, Text = "row" }) };
        items.SetViewport(1, 70, 30, 0); items.Measure(100, 70); items.Arrange(new Rect(0, 0, 100, 70));
        var measures = items.Measures;
        for (var i = 2; i < 10; i++)
        { items.SetViewport(i, 70, 30, 0); items.Measure(100, 70); items.Arrange(new Rect(0, 0, 100, 70)); }
        Assert.AreEqual(measures, items.Measures);
    }
    [TestMethod]
    public void ChangingTemplateDoesNotReuseAnIncompatibleRetainedVisual()
    {
        DrawingRecyclingDataTemplate Template() => new(item => new DrawingButton { Content = item },
            (root, item) => ((DrawingButton)root).Content = item, root => ((DrawingButton)root).Content = null);
        using var items = new DrawingSpatialItemsControl { ItemsSource = new[] { 0, 1, 2 }, ContainerRecycleLimit = 2, ItemTemplate = Template() };
        items.SetRealizationIndexes(new[] { 0 }); var first = items.ItemContainers[0].TemplateRoot!;
        items.SetRealizationIndexes(new[] { 1 }); Assert.IsFalse(first.IsDisposed);
        items.ItemTemplate = Template(); Assert.IsTrue(first.IsDisposed);
        items.SetRealizationIndexes(new[] { 2 }); Assert.IsFalse(items.ItemContainers[0].TemplateRoot!.IsDisposed);
    }
    [TestMethod]
    public void FailedRebindDisposesTheCandidateButPreservesTheVisibleContainer()
    {
        var template = new DrawingRecyclingDataTemplate(item => new DrawingTextBlock { Text = item!.ToString() },
            (root, item) => throw new InvalidOperationException("rebind"), root => ((DrawingTextBlock)root).Text = null);
        using var items = new DrawingSpatialItemsControl { ItemsSource = new[] { 0, 1, 2 }, ContainerRecycleLimit = 1, ItemTemplate = template };
        items.SetRealizationIndexes(new[] { 0 }); var recycledRoot = items.ItemContainers[0].TemplateRoot!;
        items.SetRealizationIndexes(new[] { 1 }); var visible = items.ItemContainers[0];
        Assert.ThrowsExactly<InvalidOperationException>(() => items.SetRealizationIndexes(new[] { 2 }));
        Assert.IsTrue(recycledRoot.IsDisposed); Assert.AreSame(visible, items.ItemContainers[0]); Assert.IsFalse(visible.IsDisposed);
    }
}
