using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class DrawingStackRangeSearchContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private IMxuiApplication? _application;
    [TestInitialize] public void Isolate()
    { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _application!;

    private static DrawingItemRange Reference(DrawingVirtualizingStackPanel panel, DrawingItemsLayoutContext context)
    {
        if (context.ItemCount == 0 || context.Viewport.Height == 0) return new(0, 0);
        int Bound(double position, bool byBottom)
        {
            var low = 0; var high = context.ItemCount;
            while (low < high)
            {
                var middle = low + (high - low) / 2; var bounds = panel.GetItemBounds(context, middle);
                if (byBottom ? bounds.Bottom <= position : bounds.Top < position) low = middle + 1; else high = middle;
            }
            return low;
        }
        var first = Bound(context.VerticalOffset, true);
        var last = Bound(context.VerticalOffset + context.Viewport.Height, false);
        var start = (int)Math.Max(0, (long)first - context.Overscan);
        var end = (int)Math.Min(context.ItemCount, (long)last + context.Overscan);
        return new(start, Math.Max(0, end - start));
    }

    private static DrawingItemsLayoutContext Context(int count, double offset, double height, int overscan,
        Func<int, double> prefix, bool indexed)
        => indexed ? new(count, new Size(100, height), offset, overscan, prefix, hasStableOffsets: true) :
            new(count, new Size(100, height), offset, overscan, prefix);

    [TestMethod]
    [DataRow(0d)] [DataRow(3d)] [DataRow(.1d)]
    public void IndexedRangesMatchLegacyAtEveryRowAndSpacingBoundary(double spacing)
    {
        const int count = 128;
        var random = new Random(82); var offsets = new double[count + 1];
        for (var i = 0; i < count; i++) offsets[i + 1] = offsets[i] + random.NextDouble() * 40 + .2;
        using var panel = new DrawingVirtualizingStackPanel { Spacing = spacing };
        for (var index = 0; index < count; index++)
        {
            var bounds = panel.GetItemBounds(Context(count, 0, 80, 0, i => offsets[i], false), index);
            foreach (var position in new[] { bounds.Top, Math.BitIncrement(bounds.Top),
                Math.Max(0, Math.BitDecrement(bounds.Top)), bounds.Bottom, Math.BitIncrement(bounds.Bottom),
                Math.BitDecrement(bounds.Bottom), bounds.Bottom + spacing / 2 })
            foreach (var height in new[] { 0d, .001, 40, 100000 })
            foreach (var overscan in new[] { 0, 1, int.MaxValue })
            {
                var legacy = Context(count, position, height, overscan, i => offsets[i], false);
                var indexed = Context(count, position, height, overscan, i => offsets[i], true);
                Assert.AreEqual(Reference(panel, legacy), panel.GetRealizationRange(indexed));
            }
        }
    }

    [TestMethod]
    [DataRow(1000, .5)] [DataRow(1000000, .5)] [DataRow(int.MaxValue, .5)]
    [DataRow(1000, .37)] [DataRow(1000000, .37)] [DataRow(int.MaxValue, .37)]
    public void SharedSearchAndIntervalReadsReduceWorkWithoutChangingRealizedRows(int count, double position)
    {
        var index = new DrawingMeasuredItemExtentIndex(count, 20)
            .WithMeasurements(new Dictionary<int, double> { [0] = 40, [count - 1] = 10 });
        var legacyReads = 0; var indexedReads = 0; var middle = (int)(count * position);
        var offset = index.GetOffset(middle) + middle * 3d;
        var legacy = Context(count, offset, 80, 1, key => { legacyReads++; return index.GetOffset(key); }, false);
        var indexed = Context(count, offset, 80, 1, key => { indexedReads++; return index.GetOffset(key); }, true);
        using var panel = new DrawingVirtualizingStackPanel { Spacing = 3 };
        var expected = Reference(panel, legacy); var actual = panel.GetRealizationRange(indexed);
        Assert.AreEqual(expected, actual); Assert.AreEqual(6, actual.Count);
        TestContext.WriteLine($"{count} source items at {position:P0}: {legacyReads} -> {indexedReads} prefix reads; {actual.Count} realized indexes, identical geometry.");
        // At a binary midpoint the two bounds can diverge immediately. Each
        // interval still saves its duplicate prefix read; sharing is extra.
        Assert.IsTrue(indexedReads <= legacyReads * (2d / 3d), "At least the duplicate interval prefix read should be removed.");
    }

    [TestMethod]
    public void EmptyZeroHeightAndOneRowViewportsDoNotAcquireInvalidIntervals()
    {
        using var panel = new DrawingVirtualizingStackPanel { Spacing = 3 };
        Assert.AreEqual(new DrawingItemRange(0, 0), panel.GetRealizationRange(Context(0, 0, 80, int.MaxValue, _ => throw new Exception(), true)));
        Assert.AreEqual(new DrawingItemRange(0, 0), panel.GetRealizationRange(Context(10, 0, 0, int.MaxValue, _ => throw new Exception(), true)));
        foreach (var offset in new[] { 0d, 19, 20, 21, 100 })
        {
            var indexed = Context(1, offset, 20, 0, i => i * 20d, true);
            Assert.AreEqual(Reference(panel, indexed), panel.GetRealizationRange(indexed));
        }
    }

    private sealed class CustomGeometryPanel : DrawingVirtualizingStackPanel
    {
        internal readonly List<int> Calls = new();
        public override Rect GetItemBounds(DrawingItemsLayoutContext context, int index)
        { Calls.Add(index); return base.GetItemBounds(context, index).Offset(0, index * 5); }
    }

    [TestMethod]
    public void DerivedGeometryKeepsOriginalVirtualCallsAndSearchOrderEvenForStableIndexes()
    {
        using var panel = new CustomGeometryPanel { Spacing = 3 };
        var context = Context(10000, 1200, 80, 1, i => i * 20d, true);
        var expected = Reference(panel, context); var calls = panel.Calls.ToArray(); panel.Calls.Clear();
        Assert.AreEqual(expected, panel.GetRealizationRange(context));
        CollectionAssert.AreEqual(calls, panel.Calls.ToArray());
    }

    [TestMethod]
    public void PublicCallbacksKeepTheOriginalReadOrderAndCanChangeSpacingDuringAnOffsetRead()
    {
        using var panel = new DrawingVirtualizingStackPanel();
        var calls = new List<int>();
        double Prefix(int key) { calls.Add(key); panel.Spacing = calls.Count % 3; return key * 20d; }
        var context = Context(1000, 300, 80, 1, Prefix, false);
        var expected = Reference(panel, context); var expectedCalls = calls.ToArray();
        calls.Clear(); panel.Spacing = 0;
        Assert.AreEqual(expected, panel.GetRealizationRange(context));
        CollectionAssert.AreEqual(expectedCalls, calls.ToArray());
    }

    [TestMethod]
    [DataRow(0d)] [DataRow(-1d)] [DataRow(double.NaN)] [DataRow(double.PositiveInfinity)]
    public void InvalidIntervalsStillFailInsteadOfUsingTopOnlySearch(double extent)
    {
        using var panel = new DrawingVirtualizingStackPanel();
        var legacy = Context(2, 0, 20, 0, i => i * extent, false);
        var context = Context(2, 0, 20, 0, i => i * extent, true);
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => Reference(panel, legacy));
        var actual = Assert.ThrowsExactly<InvalidOperationException>(() => panel.GetRealizationRange(context));
        Assert.AreEqual(error.Message, actual.Message);
    }

    [TestMethod]
    public void StableBoundsKeepLegacyFloatingPointAdditionOrder()
    {
        using var panel = new DrawingVirtualizingStackPanel { Spacing = .1 };
        var values = new[] { 0d, 1e16, Math.BitIncrement(1e16), Math.BitIncrement(Math.BitIncrement(1e16)) };
        var legacy = Context(3, 0, 10, 0, i => values[i], false);
        var indexed = Context(3, 0, 10, 0, i => values[i], true);
        for (var i = 0; i < 3; i++) Assert.AreEqual(panel.GetItemBounds(legacy, i), panel.GetItemBounds(indexed, i));
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void WarmIndexedRangeSearchAllocatesNoPerQueryWorkingCache()
    {
        using var panel = new DrawingVirtualizingStackPanel { Spacing = 3 };
        var context = Context(1000000, 12000, 80, 1, i => i * 20d, true);
        var saved = RenderPerformanceDiagnostics.Sink; RenderPerformanceDiagnostics.Sink = null;
        try
        {
            for (var i = 0; i < 100; i++) panel.GetRealizationRange(context);
            var start = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++) panel.GetRealizationRange(context);
            var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.AreEqual(0L, bytes); TestContext.WriteLine($"1000 warmed range queries: {bytes} bytes; index/viewport construction and callbacks excluded.");
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(3)]
    public void ItemsControlSelectsTheIndexedPathForOwnedFixedVariableSparseAndMeasuredSnapshots(int mode)
    {
        using var items = new DrawingVirtualizingItemsControl { ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel { Spacing = 3 }),
            ItemsSource = Enumerable.Range(0, 1000).ToArray(), AutoEstimateItemExtent = mode == 3,
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Height = 40 }) };
        var indexed = 0; var saved = RenderPerformanceDiagnostics.Sink;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Virtual.Range.Indexed") indexed++; };
        try
        {
            if (mode == 1) items.SetVariableViewport(1200, 80, i => i % 2 == 0 ? 20 : 40, 1);
            else if (mode == 2) items.SetSparseViewport(1200, 80, 20, new Dictionary<int, double> { [50] = 40 }, 1);
            else items.SetViewport(1200, 80, 20, 1);
            items.Measure(100, 80); items.Arrange(new Rect(0, 0, 100, 80)); items.UpdateLayout();
            Assert.IsTrue(indexed > 0); Assert.IsTrue(items.ItemContainers.Count < 12);
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }
}
