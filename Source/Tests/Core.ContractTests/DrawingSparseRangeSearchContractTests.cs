using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class DrawingSparseRangeSearchContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private IMxuiApplication? _application;
    [TestInitialize] public void Isolate()
    { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _application!;

    private static void Compare(DrawingSparseItemExtentIndex index, double top, double bottom)
    {
        var first = index.FindFirst(top); var last = index.FindLast(bottom);
        index.FindViewportBounds(top, bottom, out var actualFirst, out var actualLast);
        Assert.AreEqual(first, actualFirst); Assert.AreEqual(last, actualLast);
    }

    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(127)] [DataRow(128)]
    public void SharedBoundsKeepLegacyInclusivityAndFloatingPointNeighbours(int count)
    {
        var random = new Random(943);
        var measurements = Enumerable.Range(0, count).Where(i => i % 3 == 0)
            .ToDictionary(i => i, _ => random.NextDouble() * 40 + .2);
        var sparse = new DrawingSparseItemExtentIndex(count, .3, measurements);
        var measured = new DrawingMeasuredItemExtentIndex(count, .3).WithMeasurements(measurements);
        foreach (var index in new DrawingSparseItemExtentIndex[] { sparse, measured })
        {
            for (var i = 0; i <= count; i++)
                foreach (var top in new[] { index.GetOffset(i), Math.BitIncrement(index.GetOffset(i)), Math.BitDecrement(index.GetOffset(i)) })
                    foreach (var height in new[] { 0d, .001, 40, 100000 }) Compare(index, top, top + height);
            Compare(index, -1, -1); Compare(index, -1, 1); Compare(index, 1e10, 1e10);
            Compare(index, double.NaN, double.NaN);
            Compare(index, double.NegativeInfinity, double.PositiveInfinity);
        }
    }

    [TestMethod]
    public void CollapsedFloatingPointBoundariesRetainBothOriginalSearches()
    {
        var measurements = new Dictionary<int, double> { [0] = .2, [31] = .2, [63] = .2 };
        foreach (var index in new DrawingSparseItemExtentIndex[] {
            new DrawingSparseItemExtentIndex(64, 1e16, measurements),
            new DrawingMeasuredItemExtentIndex(64, 1e16).WithMeasurements(measurements) })
            for (var i = 0; i <= 64; i++)
            { var offset = index.GetOffset(i); Compare(index, Math.BitDecrement(offset), Math.BitIncrement(offset)); Compare(index, offset, offset); }
    }

    private sealed class CountedIndex(DrawingSparseItemExtentIndex source) : DrawingSparseItemExtentIndex(source.Count, 20)
    {
        internal int Reads;
        internal override double GetOffset(int index) { Reads++; return source.GetOffset(index); }
    }

    [TestMethod]
    [DataRow(1000, .5)] [DataRow(1000000, .5)] [DataRow(int.MaxValue, .5)]
    [DataRow(1000, .37)] [DataRow(1000000, .37)] [DataRow(int.MaxValue, .37)]
    public void PairedSearchNeverAddsPrefixWorkOrScansSourceItems(int count, double position)
    {
        var source = new DrawingMeasuredItemExtentIndex(count, 20)
            .WithMeasurements(new Dictionary<int, double> { [0] = 40, [count - 1] = 10 });
        var index = new CountedIndex(source); var top = source.GetOffset((int)(count * position));
        var first = index.FindFirst(top); var last = index.FindLast(top + 80); var oldReads = index.Reads;
        index.Reads = 0; index.FindViewportBounds(top, top + 80, out var actualFirst, out var actualLast);
        Assert.AreEqual(first, actualFirst); Assert.AreEqual(last, actualLast);
        Assert.IsTrue(index.Reads <= oldReads);
        Assert.IsTrue(index.Reads <= 2 * (int)Math.Ceiling(Math.Log(count + 1d, 2)));
        TestContext.WriteLine($"{count} items at {position:P0}: {oldReads} -> {index.Reads} prefix reads, identical {last - first} intersecting rows; CPU work only.");
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void WarmPairedQueriesAllocateNoCacheAndOldSnapshotsRemainUnchanged()
    {
        var old = new DrawingMeasuredItemExtentIndex(1000000, 20)
            .WithMeasurements(new Dictionary<int, double> { [5] = 40 });
        var current = old.WithMeasurements(new Dictionary<int, double> { [5] = 80 });
        var saved = RenderPerformanceDiagnostics.Sink; RenderPerformanceDiagnostics.Sink = null;
        try
        {
            for (var i = 0; i < 100; i++) old.FindViewportBounds(12000, 12080, out _, out _);
            var start = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++) old.FindViewportBounds(12000, 12080, out _, out _);
            var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.AreEqual(0L, bytes); Assert.AreEqual(140d, old.GetOffset(6)); Assert.AreEqual(180d, current.GetOffset(6));
            TestContext.WriteLine($"1000 warmed paired queries: {bytes} bytes; snapshot construction/diagnostic callbacks excluded.");
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void PairedQueryCpuComparisonIsReportedWithoutADeviceLatencyClaim(bool measured)
    {
        const int count = 1000000, rounds = 30000;
        var changes = Enumerable.Range(0, 8192).ToDictionary(i => i * 100, i => i % 2 == 0 ? 25d : 35d);
        DrawingSparseItemExtentIndex index = measured ? new DrawingMeasuredItemExtentIndex(count, 20).WithMeasurements(changes) :
            new DrawingSparseItemExtentIndex(count, 20, changes);
        var offsets = Enumerable.Range(0, 1000).Select(i => index.GetOffset(100000 + i * 500)).ToArray();
        var saved = RenderPerformanceDiagnostics.Sink; RenderPerformanceDiagnostics.Sink = null;
        try
        {
            foreach (var top in offsets) { Compare(index, top, top + 80); }
            var watch = System.Diagnostics.Stopwatch.StartNew(); long oldChecksum = 0, checksum = 0;
            for (var i = 0; i < rounds; i++)
            { var top = offsets[i % offsets.Length]; oldChecksum += index.FindFirst(top) + (long)index.FindLast(top + 80); }
            watch.Stop(); var oldTime = watch.Elapsed; watch.Restart();
            for (var i = 0; i < rounds; i++)
            { var top = offsets[i % offsets.Length]; index.FindViewportBounds(top, top + 80, out var first, out var last); checksum += first + (long)last; }
            watch.Stop(); Assert.AreEqual(oldChecksum, checksum);
            TestContext.WriteLine($"{(measured ? "AVL" : "sorted sparse")} / {rounds} warm queries: old={oldTime.TotalMilliseconds:F2}ms, paired={watch.Elapsed.TotalMilliseconds:F2}ms; query CPU only, diagnostic sink disabled.");
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void DefaultItemsPanelUsesPairedSearchAndKeepsOverscanAndClamping(bool automatic)
    {
        using var items = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = automatic,
            ItemsSource = Enumerable.Range(0, 1000).ToArray(),
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Height = 20 }) };
        var saved = RenderPerformanceDiagnostics.Sink; var queries = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Virtual.Range.Sparse") queries++; };
        try
        {
            if (automatic) items.SetViewport(2000, 80, 20, 1);
            else items.SetSparseViewport(2000, 80, 20, new Dictionary<int, double>(), 1);
            items.Measure(100, 80); items.Arrange(new Rect(0, 0, 100, 80)); items.UpdateLayout();
            Assert.IsNull(items.ItemsPanelRoot); Assert.IsTrue(queries > 0);
            Assert.AreEqual(99, items.RealizationStart); Assert.AreEqual(6, items.ItemContainers.Count);
            if (automatic) items.SetViewport(1e10, 80, 20, 1);
            else items.SetSparseViewport(1e10, 80, 20, new Dictionary<int, double>(), 1);
            Assert.AreEqual(19920d, items.VerticalOffset);
            Assert.AreEqual(995, items.RealizationStart); Assert.AreEqual(5, items.ItemContainers.Count);
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }
}
