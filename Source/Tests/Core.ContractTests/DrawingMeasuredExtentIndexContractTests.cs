using System.Collections.ObjectModel;
using System.Collections.Specialized;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class DrawingMeasuredExtentIndexContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private IMxuiApplication? _application;
    [TestInitialize] public void Isolate()
    { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _application!;

    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)]
    public void IncrementalPrefixesAndBoundarySearchMatchFullRebuildForEveryInsertionOrder(int order)
    {
        const int count = 512;
        var random = new Random(812);
        var keys = Enumerable.Range(0, count).ToArray();
        if (order == 1) Array.Reverse(keys);
        if (order == 2)
            for (var i = keys.Length - 1; i > 0; i--)
            { var j = random.Next(i + 1); (keys[i], keys[j]) = (keys[j], keys[i]); }
        var measurements = new Dictionary<int, double>();
        var change = new Dictionary<int, double>();
        var index = new DrawingMeasuredItemExtentIndex(count, 20);
        foreach (var key in keys)
        {
            change.Clear(); change[key] = measurements[key] = random.Next(1, 100);
            index = index.WithMeasurements(change);
        }
        // Updating an existing measurement includes returning it to the estimate.
        for (var i = 0; i < count; i += 3)
        { change.Clear(); change[i] = measurements[i] = 20; index = index.WithMeasurements(change); }
        var full = new DrawingSparseItemExtentIndex(count, 20, measurements);
        Assert.AreEqual(full.TotalExtent, index.TotalExtent);
        for (var i = 0; i <= count; i++)
        {
            Assert.AreEqual(full.GetOffset(i), index.GetOffset(i));
            foreach (var position in new[] { full.GetOffset(i) - .25, full.GetOffset(i), full.GetOffset(i) + .25 })
            { Assert.AreEqual(full.FindFirst(position), index.FindFirst(position)); Assert.AreEqual(full.FindLast(position), index.FindLast(position)); }
        }
    }

    [TestMethod]
    public void OldSnapshotsRemainUnchangedAndUnchangedMeasurementsReuseTheIndex()
    {
        var empty = new DrawingMeasuredItemExtentIndex(100, 20);
        var first = empty.WithMeasurements(new Dictionary<int, double> { [0] = 40, [70] = 10 });
        var second = first.WithMeasurements(new Dictionary<int, double> { [0] = 10, [50] = 70 });
        Assert.AreEqual(2000d, empty.TotalExtent); Assert.AreEqual(2010d, first.TotalExtent);
        Assert.AreEqual(2030d, second.TotalExtent);
        Assert.AreEqual(40d, first.GetOffset(1)); Assert.AreEqual(10d, second.GetOffset(1));
        Assert.AreSame(second, second.WithMeasurements(new Dictionary<int, double>()));
        Assert.AreSame(second, second.WithMeasurements(new Dictionary<int, double> { [50] = 70 }));
    }

    [TestMethod]
    [DataRow(-1, 10d)] [DataRow(10, 10d)] [DataRow(0, 0d)] [DataRow(0, -1d)]
    [DataRow(0, double.NaN)] [DataRow(0, double.PositiveInfinity)]
    public void InvalidMeasurementNeverChangesThePublishedIndex(int key, double value)
    {
        var old = new DrawingMeasuredItemExtentIndex(10, 20).WithMeasurements(new Dictionary<int, double> { [2] = 30 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => old.WithMeasurements(new Dictionary<int, double> { [1] = 40, [key] = value }));
        Assert.AreEqual(210d, old.TotalExtent); Assert.AreEqual(70d, old.GetOffset(3));
    }

    [TestMethod]
    public void OverflowingBatchFailsWithoutPublishingAnyEarlierEntry()
    {
        var old = new DrawingMeasuredItemExtentIndex(10, 20);
        Assert.ThrowsExactly<InvalidOperationException>(() => old.WithMeasurements(new Dictionary<int, double>
        { [1] = 40, [2] = double.MaxValue, [3] = double.MaxValue }));
        Assert.AreEqual(200d, old.TotalExtent); Assert.AreEqual(40d, old.GetOffset(2));
    }

    [TestMethod]
    public void MaximumItemCountStillUsesOnlySparseMeasurements()
    {
        var index = new DrawingMeasuredItemExtentIndex(int.MaxValue, 2)
            .WithMeasurements(new Dictionary<int, double> { [1] = 4, [int.MaxValue - 2] = 8 });
        Assert.AreEqual((double)int.MaxValue * 2 + 8, index.TotalExtent);
        var position = ((double)int.MaxValue - 2) * 2 + 2;
        Assert.AreEqual(position, index.GetOffset(int.MaxValue - 2));
        Assert.AreEqual(int.MaxValue - 2, index.FindFirst(position + 3));
        Assert.AreEqual(int.MaxValue - 1, index.FindLast(position + 3));
    }

    [TestMethod]
    [DataRow(1000)] [DataRow(1000000)] [DataRow(int.MaxValue)]
    public void SpacedPanelVisibilitySearchRemainsLogarithmicRatherThanScanningTheSource(int count)
    {
        var index = new DrawingMeasuredItemExtentIndex(count, 20)
            .WithMeasurements(new Dictionary<int, double> { [0] = 40, [count - 1] = 10 });
        var reads = 0; var middle = count / 2;
        var context = new DrawingItemsLayoutContext(count, new Size(100, 80), index.GetOffset(middle) + middle * 3d,
            1, key => { reads++; return index.GetOffset(key); });
        using var panel = new DrawingVirtualizingStackPanel { Spacing = 3 };
        var range = panel.GetRealizationRange(context);
        Assert.IsTrue(range.Start <= middle && range.Start + (long)range.Count > middle);
        Assert.IsTrue(range.Count <= 7);
        var logarithmicLimit = 6 * (int)Math.Ceiling(Math.Log(count + 1d, 2)) + 6;
        Assert.IsTrue(reads <= logarithmicLimit);
        TestContext.WriteLine($"{count} source items, {range.Count} realized indexes, {reads} prefix reads; custom panel semantics retained.");
    }

    [TestMethod]
    public void EmptySourcesAndInvalidBaselinesKeepTheExistingValidationRules()
    {
        var empty = new DrawingMeasuredItemExtentIndex(0, 20);
        Assert.AreEqual(0d, empty.TotalExtent); Assert.AreEqual(0d, empty.GetOffset(0));
        Assert.AreEqual(0, empty.FindFirst(100)); Assert.AreEqual(0, empty.FindLast(100));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingMeasuredItemExtentIndex(-1, 20));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingMeasuredItemExtentIndex(10, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingMeasuredItemExtentIndex(10, double.NaN));
        Assert.ThrowsExactly<InvalidOperationException>(() => new DrawingMeasuredItemExtentIndex(2, double.MaxValue));
    }

    [TestMethod]
    public void FractionalMeasurementsRemainEquivalentAwayFromFloatingPointBoundaryRounding()
    {
        var measurements = new Dictionary<int, double>();
        var index = new DrawingMeasuredItemExtentIndex(1000, .3);
        var random = new Random(341);
        for (var step = 0; step < 200; step++)
        {
            var key = random.Next(1000); var value = random.NextDouble() * 10 + .2;
            measurements[key] = value;
            index = index.WithMeasurements(new Dictionary<int, double> { [key] = value });
        }
        var full = new DrawingSparseItemExtentIndex(1000, .3, measurements);
        Assert.AreEqual(full.TotalExtent, index.TotalExtent, 1e-9);
        for (var i = 0; i <= 1000; i++)
        {
            Assert.AreEqual(full.GetOffset(i), index.GetOffset(i), 1e-9);
            if (i == 1000) continue;
            var middle = (full.GetOffset(i) + full.GetOffset(i + 1)) / 2;
            Assert.AreEqual(full.FindFirst(middle), index.FindFirst(middle));
            Assert.AreEqual(full.FindLast(middle), index.FindLast(middle));
        }
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void HundredsOfSmallChangesAllocateSearchPathsInsteadOfRebuildingAllMeasuredRows()
    {
        const int count = 8192, updates = 100;
        var all = Enumerable.Range(0, count).ToDictionary(i => i, i => i % 2 == 0 ? 25d : 35d);
        var change = new Dictionary<int, double> { [count - 1] = 25 };
        var incremental = new DrawingMeasuredItemExtentIndex(count * 10, 20).WithMeasurements(all);
        incremental = incremental.WithMeasurements(change); // warm the path
        var saved = RenderPerformanceDiagnostics.Sink; RenderPerformanceDiagnostics.Sink = null;
        try
        {
            var start = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < updates; i++)
            { change[count - 1] = i % 2 == 0 ? 35 : 25; incremental = incremental.WithMeasurements(change); }
            watch.Stop(); var incrementalBytes = GC.GetAllocatedBytesForCurrentThread() - start; var incrementalTime = watch.Elapsed;
            DrawingSparseItemExtentIndex full = new(count * 10, 20, all);
            start = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
            for (var i = 0; i < updates; i++)
            { all[count - 1] = i % 2 == 0 ? 35 : 25; full = new(count * 10, 20, all); }
            watch.Stop(); var fullBytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.AreEqual(full.TotalExtent, incremental.TotalExtent);
            Assert.IsTrue(incrementalBytes < fullBytes / 10, "Updating one row must not allocate proportional to all known measurements.");
            TestContext.WriteLine($"{count} measured rows / {updates} one-row changes: incremental={incrementalBytes} bytes, {incrementalTime.TotalMilliseconds:F2}ms; full={fullBytes} bytes, {watch.Elapsed.TotalMilliseconds:F2}ms. Index CPU work only, not device latency.");
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    private static void Layout(DrawingVirtualizingItemsControl items, double width = 100, double height = 80)
    { items.Measure(width, height); items.Arrange(new Rect(0, 0, width, height)); items.UpdateLayout(); }

    private sealed class CountedAutomaticItems : DrawingVirtualizingItemsControl
    {
        internal int Measures;
        protected override Size MeasureOverride(Size constraint) { Measures++; return base.MeasureOverride(constraint); }
    }

    [TestMethod]
    public void ExplicitAutomaticRefreshStillInvalidatesMeasurementWithoutRebuildingTheIndex()
    {
        using var items = new CountedAutomaticItems { AutoEstimateItemExtent = true,
            ItemsSource = Enumerable.Range(0, 100).ToArray(), ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Height = 48 }) };
        items.SetViewport(0, 80, 20, 0); Layout(items);
        var measures = items.Measures; var indexUpdates = 0; var saved = RenderPerformanceDiagnostics.Sink;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) =>
        { if (stage is "Virtual.Estimate.Update" or "Virtual.Estimate.Rebase") indexUpdates++; };
        try
        {
            items.RefreshViewport(); Layout(items);
            Assert.IsTrue(items.Measures > measures); Assert.AreEqual(0, indexUpdates);
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    [TestMethod]
    public void AutomaticScrollingUpdatesOnlyNewMeasurementsAndStablePixelsDoNotRebuild()
    {
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true,
            ItemsSource = Enumerable.Range(0, 10000).ToArray(),
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Height = 48, Text = "row" }) };
        items.SetViewport(0, 80, 20, 1); Layout(items);
        var rebuilds = 0; var updates = 0; var saved = RenderPerformanceDiagnostics.Sink;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) =>
        { if (stage is "Virtual.Estimate.Index" or "Virtual.Estimate.Rebase") rebuilds++; if (stage == "Virtual.Estimate.Update") updates++; };
        try
        {
            for (var i = 1; i < 6; i++) { items.SetViewport(i, 80, 20, 1); Layout(items); }
            Assert.AreEqual(0, updates); Assert.AreEqual(0, rebuilds);
            for (var i = 1; i <= 40; i++) { items.SetViewport(i * 48, 80, 20, 1); Layout(items); }
            Assert.IsTrue(updates > 0); Assert.AreEqual(0, rebuilds);
            Assert.IsTrue(items.ItemContainers.Count < 12);
            foreach (var row in items.ItemContainers) Assert.AreEqual(48d, items.GetItemBounds((int)row.Item!).Height);
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    [TestMethod]
    public void FailedRealizationRetainsOldGeometryAndPendingMeasurementForRetry()
    {
        var fail = false;
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true,
            ItemsSource = Enumerable.Range(0, 5).ToArray(),
            ItemTemplate = new DrawingDataTemplate(item => fail && (int)item! == 1 ? throw new InvalidOperationException("factory") :
                new DrawingTextBlock { Height = 80, Text = "row" }) };
        items.SetViewport(0, 50, 80, 0); Layout(items, height: 50);
        var old = items.ItemContainers[0]; fail = true; ((DrawingTextBlock)old.TemplateRoot!).Height = 20;
        Assert.ThrowsExactly<InvalidOperationException>(() => items.Measure(100, 50));
        Assert.AreSame(old, items.ItemContainers[0]); Assert.IsFalse(old.IsDisposed);
        Assert.AreEqual(400d, items.TotalExtent); Assert.AreEqual(80d, items.GetItemBounds(0).Height);
        fail = false; items.RefreshViewport(); Layout(items, height: 50);
        Assert.AreEqual(340d, items.TotalExtent); Assert.AreEqual(20d, items.GetItemBounds(0).Height);
        Assert.AreEqual(20d, items.GetItemBounds(1).Top);
    }

    [TestMethod]
    public void SameCountSourceReplacementCollectionEditsAndDisableDoNotReuseOldMeasurements()
    {
        var source = new ObservableCollection<int>(Enumerable.Range(0, 20));
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true, ItemsSource = source,
            ItemTemplate = new DrawingDataTemplate(item => new DrawingTextBlock { Height = 20 + (int)item! }) };
        items.SetViewport(0, 80, 32, 0); Layout(items);
        source[0] = 50; Layout(items); Assert.AreEqual(70d, items.GetItemBounds(0).Height);
        items.ItemsSource = Enumerable.Range(100, 20).ToArray(); Layout(items);
        Assert.AreEqual(120d, items.GetItemBounds(0).Height);
        items.AutoEstimateItemExtent = false; Layout(items); Assert.AreEqual(32d, items.GetItemBounds(0).Height);
        items.AutoEstimateItemExtent = true; Layout(items); Assert.AreEqual(120d, items.GetItemBounds(0).Height);
    }

    private sealed class WidthSensitiveRow : DrawingElement
    { protected override Size MeasureOverride(Size constraint) => new(constraint.Width, constraint.Width < 150 ? 80 : 40); }

    private sealed class SourceChangingRow : DrawingElement
    {
        internal Action? Change;
        protected override Size MeasureOverride(Size constraint)
        { var change = Change; Change = null; change?.Invoke(); return new Size(100, 40); }
    }

    [TestMethod]
    public void SourceReplacementInsideMeasureDoesNotPublishARetiredRowsHeight()
    {
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true,
            ItemsSource = Enumerable.Range(0, 10).ToArray() };
        items.ItemTemplate = new DrawingDataTemplate(_ => new SourceChangingRow
        { Change = () => items.ItemsSource = Array.Empty<int>() });
        items.SetViewport(0, 80, 32, 0); Layout(items);
        Assert.AreEqual(0d, items.TotalExtent); Assert.AreEqual(0, items.ItemContainers.Count);
        items.RefreshViewport(); Assert.AreEqual(0d, items.TotalExtent);
    }

    [TestMethod]
    public void WidthInvalidationAndNewEstimateStillRemeasureAndRebase()
    {
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true,
            ItemsSource = Enumerable.Range(0, 20).ToArray(), ItemTemplate = new DrawingDataTemplate(_ => new WidthSensitiveRow()) };
        items.SetViewport(0, 80, 32, 0); Layout(items); Assert.AreEqual(80d, items.GetItemBounds(0).Height);
        Layout(items, 200); Assert.AreEqual(40d, items.GetItemBounds(0).Height);
        items.SetViewport(0, 80, 60, 0); Layout(items, 200);
        Assert.AreEqual(40d, items.GetItemBounds(0).Height);
        Assert.AreEqual(60d, items.GetItemBounds(19).Height);
    }

    private sealed class CapturingPanel : DrawingVirtualizingStackPanel
    {
        internal DrawingItemsLayoutContext? Context;
        public override DrawingItemRange GetRealizationRange(DrawingItemsLayoutContext context)
        { Context = context; return base.GetRealizationRange(context); }
    }

    [TestMethod]
    public void PanelSpacingUsesUpdatedPrefixesWithoutChangingAnOldContext()
    {
        var panel = new CapturingPanel { Spacing = 3 };
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true,
            ItemsPanel = new DrawingItemsPanelTemplate(() => panel), ItemsSource = Enumerable.Range(0, 10).ToArray(),
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Height = 40 }) };
        items.SetViewport(0, 80, 20, 0); Layout(items);
        var oldContext = panel.Context!; var oldTotal = oldContext.GetItemOffset(10);
        var oldFirst = oldContext.GetItemExtent(0);
        ((DrawingTextBlock)items.ItemContainers[0].TemplateRoot!).Height = 70; Layout(items);
        Assert.AreEqual(oldTotal, oldContext.GetItemOffset(10)); Assert.AreEqual(oldFirst, oldContext.GetItemExtent(0));
        Assert.AreEqual(70d, items.GetItemBounds(0).Height); Assert.AreEqual(73d, items.GetItemBounds(1).Top);
        Assert.AreEqual(panel.Context!.GetItemOffset(10) + 27, items.TotalExtent);
    }

    [TestMethod]
    public void ShrinkingTheLastMeasuredRowClampsTheBottomAndRetainsItsContainer()
    {
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true,
            ItemsSource = Enumerable.Range(0, 100).ToArray(),
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Height = 80 }) };
        items.SetViewport(9000, 80, 80, 0); Layout(items);
        var last = items.ItemContainers.Single();
        ((DrawingTextBlock)last.TemplateRoot!).Height = 20; Layout(items);
        Assert.AreEqual(7940d, items.TotalExtent); Assert.AreEqual(7860d, items.VerticalOffset);
        Assert.AreSame(last, items.ItemContainers.Single(row => (int)row.Item! == 99));
        Assert.AreEqual(20d, items.GetItemBounds(99).Height);
    }

    [TestMethod]
    public void SourceShrinkDiscardsMeasuredIndexesBeyondTheNewCount()
    {
        var source = new ObservableCollection<int>(Enumerable.Range(0, 20));
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true, ItemsSource = source,
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Height = 48 }) };
        items.SetViewport(500, 80, 32, 0); Layout(items);
        while (source.Count > 2) source.RemoveAt(source.Count - 1);
        Layout(items); Layout(items);
        Assert.AreEqual(96d, items.TotalExtent); Assert.AreEqual(16d, items.VerticalOffset);
        Assert.AreEqual(2, items.ItemContainers.Count);
        Assert.AreEqual(48d, items.GetItemBounds(1).Top);
    }

    [TestMethod]
    [DataRow(true, 4)] [DataRow(true, 0)] [DataRow(true, 2)]
    [DataRow(false, 4)] [DataRow(false, 0)] [DataRow(false, 2)]
    public void ListBoxKeepsMeasuredBoundsWhenRemovingAnItem(bool horizontal, int removed)
    {
        var source = new ObservableCollection<int>(new[] { 52, 61, 73, 54, 68 });
        using var list = new DrawingListBox
        {
            ItemsSource = source,
            ItemExtent = 32,
            Template = new DrawingControlTemplate(_ => new DrawingListBoxPresenter(),
                context => context.RegisterName("PART_ItemsPresenter", context.Root)),
            ItemContainerTheme = new DrawingControlTheme(typeof(DrawingListBoxItem), template:
                new DrawingControlTemplate(_ => new DrawingContentPresenter(),
                    context => context.RegisterName("PART_ContentPresenter", context.Root))),
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel
            { Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical }),
            ItemTemplate = new DrawingDataTemplate(item => new DrawingBorder
            { Width = horizontal ? (int)item! : 30, Height = horizontal ? 30 : (int)item! })
        };
        void LayoutList()
        {
            list.Measure(480, 400);
            list.Arrange(new Rect(0, 0, 480, 400));
            list.UpdateLayout();
        }
        LayoutList();
        var presenter = list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter");
        var rows = (DrawingVirtualizingItemsControl)presenter.Items!;
        if (!horizontal)
            rows.AutoEstimateItemExtent = true;
        LayoutList();
        LayoutList();
        Assert.AreEqual(5, rows.ItemContainers.Count);
        Assert.AreEqual(source.Sum(), rows.TotalExtent, .1);

        list.SelectedIndex = removed;
        list.SelectionChanged += (_, _) => _ = rows.GetItemBounds(0);
        source.RemoveAt(removed);
        LayoutList();
        Assert.AreEqual(source.Count, rows.ItemContainers.Count);
        Assert.AreEqual(source.Sum(), rows.TotalExtent, .1);
        var offset = 0;
        for (var i = 0; i < source.Count; i++)
        {
            var bounds = rows.GetItemBounds(i);
            Assert.AreEqual(offset, horizontal ? bounds.Left : bounds.Top, .1);
            Assert.AreEqual(source[i], horizontal ? bounds.Width : bounds.Height, .1);
            offset += source[i];
        }
    }

    private sealed class RangeSource(IEnumerable<int> items) : ObservableCollection<int>(items)
    {
        public void RemoveRange(int index, int count)
        {
            var removed = new List<int>(count);
            CheckReentrancy();
            for (var i = 0; i < count; i++)
            {
                removed.Add(Items[index]);
                Items.RemoveAt(index);
            }
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, index));
        }
    }

    [TestMethod]
    public void MeasuredCollectionEditsMatchAnOrdinaryStackAcrossOneThousandChanges()
    {
        var source = new RangeSource(new[] { 25, 40, 35, 60, 56 });
        var template = new DrawingDataTemplate(item => new DrawingBorder { Height = (int)item! });
        using var automatic = new DrawingVirtualizingItemsControl
        {
            AutoEstimateItemExtent = true, ItemsSource = source, ItemTemplate = template,
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel())
        };
        using var ordinary = new DrawingVirtualizingItemsControl
        {
            ItemsSource = source, ItemTemplate = template,
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingStack())
        };
        automatic.SetViewport(0, 4000, 32, 0);
        ordinary.SetViewport(0, 4000, 32, 0);
        Layout(automatic, height: 4000);
        Layout(ordinary, height: 4000);
        var random = new Random(201);
        for (var step = 0; step < 1000; step++)
        {
            var action = step % 8;
            if (source.Count < 3 || action < 3)
                source.Insert(random.Next(source.Count + 1), random.Next(20, 90));
            else if (action == 3)
                source.RemoveAt(random.Next(source.Count));
            else if (action == 4)
                source.Move(random.Next(source.Count), random.Next(source.Count));
            else if (action == 5)
                source[random.Next(source.Count)] = random.Next(20, 90);
            else if (action == 6)
                source.RemoveRange(random.Next(source.Count - 1), 2);
            else if (step % 32 == 7)
                source.Clear();
            else
                source.Move(random.Next(source.Count), random.Next(source.Count));

            Layout(automatic, height: 4000);
            Layout(ordinary, height: 4000);
            Assert.AreEqual(ordinary.TotalExtent, automatic.TotalExtent, .1, $"Extent at step {step}");
            Assert.AreEqual(source.Count, automatic.ItemContainers.Count);
            for (var i = 0; i < source.Count; i++)
            {
                var expected = ordinary.GetItemBounds(i);
                var observed = automatic.GetItemBounds(i);
                Assert.AreEqual(expected.Top, observed.Top, .1, $"Position {i} at step {step}");
                Assert.AreEqual(expected.Height, observed.Height, .1, $"Height {i} at step {step}");
            }
        }
    }

    [TestMethod]
    public void ExternalSparseDictionaryStillRequiresExplicitRefresh()
    {
        var external = new Dictionary<int, double> { [0] = 40 };
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true, ItemsSource = new[] { 0, 1, 2 } };
        items.SetSparseViewport(0, 50, 20, external, 0);
        external[0] = 70;
        items.SetSparseViewport(1, 50, 20, external, 0); Assert.AreEqual(40d, items.GetItemBounds(0).Height);
        items.RefreshViewport(); Assert.AreEqual(70d, items.GetItemBounds(0).Height);
        Assert.AreEqual(110d, items.TotalExtent);
    }
}
