using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingVirtualizationWorkContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private sealed class CountedText : DrawingTextBlock
    {
        public int Measures;
        protected override Size MeasureOverride(Size constraint) { Measures++; return base.MeasureOverride(constraint); }
    }
    private sealed class CountedContainer : DrawingItemContainer
    {
        public int Measures;
        public CountedContainer(object? item, IDrawingDataTemplate template)
        { Item = item; DataContext = item; Template = new DrawingControlTemplate(_ => template.Create(item)); }
        protected override Size MeasureOverride(Size constraint) { Measures++; return base.MeasureOverride(constraint); }
    }
    private sealed class CountedItems : DrawingVirtualizingItemsControl
    {
        protected override DrawingItemContainer CreateContainer(object? item, IDrawingDataTemplate template) => new CountedContainer(item, template);
    }
    private sealed class ObservedItems : DrawingSpatialItemsControl
    {
        public int LogicalChanges, VisualChanges;
        protected override DrawingItemContainer CreateContainer(object? item, IDrawingDataTemplate template)
        {
            var container = base.CreateContainer(item, template);
            container.LogicalParentChanged += (_, _) => LogicalChanges++;
            container.VisualParentChanged += (_, _) => VisualChanges++;
            return container;
        }
    }

    [TestMethod]
    [DataRow(DrawingSpatialLayout.UniformGrid)]
    [DataRow(DrawingSpatialLayout.Horizontal)]
    [DataRow(DrawingSpatialLayout.Wrap)]
    public void ThemedScrollingReportsBoundedRealizationAndReuse(DrawingSpatialLayout layout)
    {
        var app = TestAppContext.EnsureInitialized(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        var saved = RenderPerformanceDiagnostics.Sink;
        var timings = new Dictionary<string, double>();
        RenderPerformanceDiagnostics.Sink = (stage, subject, elapsed) =>
        {
            var key = stage == "Styles.Batch.Callback" ? stage + "." + subject : stage;
            timings.TryGetValue(key, out var value); timings[key] = value + elapsed.TotalMilliseconds;
        };
        try
        {
            using var items = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 100000).ToArray(),
                Layout = layout, Columns = 100, ItemWidth = 120, ItemHeight = 36, ContainerRecycleLimit = 128,
                RealizationDiagnostics = new(), ItemTemplate = new DrawingRecyclingDataTemplate(
                    item => new DrawingButton { Content = "Cell " + item, Height = 34 },
                    (root, item) => ((DrawingButton)root).Content = "Cell " + item,
                    root => ((DrawingButton)root).Content = "") };
            using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = items, Height = 180 };
            using var scene = new DrawingScene(); scene.Children.Add(viewer);
            using var styling = theme.Attach(items);
            viewer.Measure(640, 180); viewer.Arrange(new Rect(0, 0, 640, 180)); viewer.UpdateLayout(); timings.Clear();
            for (var i = 1; i <= 30; i++)
            {
                if (layout == DrawingSpatialLayout.Horizontal) viewer.ScrollTo(i * 120, 0);
                else viewer.ScrollTo(i * 36);
                viewer.UpdateLayout();
                Assert.IsTrue(items.ItemContainers.Count <= 64);
                Assert.IsTrue(items.RecycledContainerCount <= 128);
            }
            var counters = items.RealizationDiagnostics!;
            TestContext.WriteLine($"{layout}: create={counters.CreatedContainers}, reuse={counters.ReusedContainers}, " +
                $"retain={counters.RetainedContainers}, attach={counters.AttachedContainers}, detach={counters.DetachedContainers}; " +
                string.Join("; ", timings.Select(p => $"{p.Key}={p.Value:F2}ms")) + "; CPU contract work only, not device/frame latency.");
            Assert.IsTrue(counters.ReusedContainers > 0, "A themed container must remain eligible for the explicitly enabled pool.");
            var created = counters.CreatedContainers;
            for (var i = 31; i <= 45; i++)
            {
                if (layout == DrawingSpatialLayout.Horizontal) viewer.ScrollTo(i * 120, 0); else viewer.ScrollTo(i * 36);
                viewer.UpdateLayout();
            }
            Assert.AreEqual(created, counters.CreatedContainers, "Steady one-row/column scrolling must reuse the warmed bounded pool.");
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; app.Styles.Remove(theme); }
    }

    [TestMethod]
    public void AutomaticEstimationDoesNotRemeasureUnchangedRetainedRowsDuringArrange()
    {
        using var items = new CountedItems { AutoEstimateItemExtent = true,
            ItemsSource = Enumerable.Range(0, 1000).ToArray(),
            ItemTemplate = new DrawingDataTemplate(item => new CountedText { Height = (int)item! % 3 == 0 ? 54 : 30, Text = "row " + item }) };
        using var viewer = new DrawingScrollViewer { Items = items, ItemExtent = 32, Height = 120 };
        viewer.Measure(240, 120); viewer.Arrange(new Rect(0, 0, 240, 120)); viewer.UpdateLayout();
        var retained = items.ItemContainers.First(c => (int)c.Item! == 2);
        var text = (CountedText)retained.TemplateRoot!; var before = text.Measures;
        var containerBefore = ((CountedContainer)retained).Measures;
        for (var i = 1; i <= 40; i++) { viewer.ScrollTo(i); viewer.UpdateLayout(); }
        Assert.IsTrue(items.ItemContainers.Contains(retained));
        Assert.AreEqual(before, text.Measures,
            "Crossing a window must not alternate unbounded and finite measurement of retained rows.");
        Assert.AreEqual(containerBefore, ((CountedContainer)retained).Measures,
            "The owned wrapper must retain its valid unbounded estimate too, not merely the fixed-height child.");
        text.Height = 60; viewer.UpdateLayout();
        Assert.IsTrue(text.Measures > before);
        Assert.AreEqual(60d, items.GetItemBounds(2).Height);
    }

    [TestMethod]
    public void DiagnosticsAreOptionalResettableAndDoNotReplaceFailureAtomicity()
    {
        using var items = new DrawingSpatialItemsControl { ItemsSource = new[] { 0, 1, 2 },
            ItemTemplate = new DrawingDataTemplate(item => (int)item! == 2 ? throw new InvalidOperationException("factory") : new DrawingTextBlock()) };
        Assert.IsNull(items.RealizationDiagnostics);
        var diagnostics = new DrawingItemsRealizationDiagnostics(); items.RealizationDiagnostics = diagnostics;
        items.SetRealizationIndexes(new[] { 0 }); var old = items.ItemContainers[0];
        items.SetRealizationIndexes(new[] { 0, 1 });
        Assert.AreEqual(2L, diagnostics.CreatedContainers); Assert.AreEqual(1L, diagnostics.RetainedContainers);
        Assert.AreEqual(2L, diagnostics.AttachedContainers);
        Assert.ThrowsExactly<InvalidOperationException>(() => items.SetRealizationIndexes(new[] { 2 }));
        Assert.AreSame(old, items.ItemContainers[0]); Assert.IsFalse(old.IsDisposed);
        diagnostics.Reset(); Assert.AreEqual(0L, diagnostics.CreatedContainers); Assert.AreEqual(0L, diagnostics.RealizationUpdates);
        items.RealizationDiagnostics = null; items.SetRealizationIndexes(new[] { 1 });
        Assert.AreEqual(0L, diagnostics.DetachedContainers);
    }

    [TestMethod]
    public void RecycledAutomaticRowsKeepTheirOwnHeightAndRefreshChangedContent()
    {
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true,
            ItemsSource = Enumerable.Range(0, 10000).ToArray(), ContainerRecycleLimit = 32, RealizationDiagnostics = new(),
            ItemTemplate = new DrawingRecyclingDataTemplate(
                item => new DrawingTextBlock { Text = "row " + item, Height = (int)item! % 3 == 0 ? 54 : 30 },
                (root, item) => { var text = (DrawingTextBlock)root; text.Text = "row " + item; text.Height = (int)item! % 3 == 0 ? 54 : 30; },
                root => ((DrawingTextBlock)root).Text = "") };
        using var viewer = new DrawingScrollViewer { Items = items, ItemExtent = 32, Height = 120 };
        viewer.Measure(240, 120); viewer.Arrange(new Rect(0, 0, 240, 120)); viewer.UpdateLayout();
        for (var i = 1; i <= 80; i++)
        {
            viewer.ScrollTo(i * 30); viewer.UpdateLayout();
            for (var j = 0; j < items.ItemContainers.Count; j++)
            {
                var container = items.ItemContainers[j]; var index = (int)container.Item!;
                var text = (DrawingTextBlock)container.TemplateRoot!;
                Assert.AreEqual("row " + index, text.Text);
                Assert.AreEqual(index % 3 == 0 ? 54d : 30d, items.GetItemBounds(index).Height);
                Assert.AreEqual(index, items.RealizationStart + j);
            }
            Assert.IsTrue(items.ItemContainers.Count < 12); Assert.IsTrue(items.RecycledContainerCount <= 32);
        }
        Assert.IsTrue(items.RealizationDiagnostics!.ReusedContainers > 50);
        Assert.IsTrue(items.RealizationDiagnostics.CreatedContainers < 24);
        var roots = items.ItemContainers.Select(c => c.TemplateRoot!).ToArray(); items.Dispose();
        Assert.IsTrue(roots.All(root => root.IsDisposed));
    }

    [TestMethod]
    public void SwitchingLayoutsPreservesSortedDataAndBoundedThemedPool()
    {
        var generated = new List<DrawingButton>();
        using var themeRoot = new DrawingPanel();
        using var styling = new AntDesignTheme().Attach(themeRoot);
        using var items = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 100000).ToArray(),
            Columns = 100, ItemWidth = 120, ItemHeight = 36, ContainerRecycleLimit = 128, RealizationDiagnostics = new(),
            ItemTemplate = new DrawingRecyclingDataTemplate(item => { var button = new DrawingButton { Content = "Cell " + item }; generated.Add(button); return button; },
                (root, item) => ((DrawingButton)root).Content = "Cell " + item, root => ((DrawingButton)root).Content = "") };
        themeRoot.Children.Add(items);
        for (var round = 0; round < 5; round++)
            foreach (var mode in new[] { DrawingSpatialLayout.UniformGrid, DrawingSpatialLayout.Horizontal, DrawingSpatialLayout.Wrap })
            {
                items.Layout = mode; items.SetViewport(new Rect(0, 0, 640, 180));
                items.Measure(640, 180); items.Arrange(new Rect(0, 0, 640, 180));
                var indexes = items.RealizationIndexes;
                Assert.IsTrue(indexes.Count <= 64); Assert.IsTrue(items.RecycledContainerCount <= 128);
                for (var i = 0; i < indexes.Count; i++)
                {
                    Assert.AreEqual(indexes[i], (int)items.ItemContainers[i].Item!);
                    if (i > 0) Assert.IsTrue(indexes[i] > indexes[i - 1]);
                    var button = (DrawingButton)items.ItemContainers[i].TemplateRoot!;
                    Assert.AreEqual("Cell " + indexes[i], button.Content);
                    Assert.IsNotNull(button.TemplateRoot, "Batch must flush themed templates before layout.");
                }
            }
        Assert.IsTrue(items.RealizationDiagnostics!.ReusedContainers > 0);
        items.Dispose(); Assert.AreEqual(0, items.RecycledContainerCount);
        Assert.IsTrue(generated.All(root => root.IsDisposed), "Both active and inactive generated roots must be released.");
    }

    [TestMethod]
    public void AttachmentBatchKeepsTreeCallbacksSynchronousAndLaterResourceChangesLive()
    {
        using var items = new ObservedItems { ItemsSource = new[] { 0, 1, 2 },
            ItemTemplate = new DrawingDataTemplate(item => new DrawingTextBlock { Text = "row " + item }) };
        items.SetRealizationIndexes(new[] { 0, 1 }); Assert.AreEqual(2, items.LogicalChanges); Assert.AreEqual(2, items.VisualChanges);
        var old = items.ItemContainers[0].TemplateRoot!;
        // Explicit item factory does not change; implicit templates used inside a
        // returned content presenter still observe live scope collection changes.
        using var data = new DrawingSpatialItemsControl { ItemsSource = new[] { 0 },
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingContentPresenter { Content = "caption" }) };
        data.SetRealizationIndexes(new[] { 0 });
        var presenter = (DrawingContentPresenter)data.ItemContainers[0].TemplateRoot!;
        var original = presenter.PresentedContent!;
        data.DataTemplates.Add(new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "updated" }, typeof(string)));
        Assert.IsTrue(original.IsDisposed); Assert.AreEqual("updated", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        items.SetRealizationIndexes(new[] { 1 }); Assert.IsTrue(old.IsDisposed);
    }
}
