using System.Collections.Concurrent;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class PagedItemsSourceContractTests
{
    // Explicit deterministic inline dispatcher, not a claim about platform UI dispatchers.
    private sealed class InlineDispatcher : MxuiDispatcherBase
    { public override bool IsInvokeRequired => false; protected override void Post(Action action) => action(); }
    private sealed class Provider : IAsyncIndexedDataSource<int>
    {
        internal readonly ConcurrentQueue<(DataPageRequest Request, CancellationToken Token, TaskCompletionSource<DataPage<int>> Completion)> Calls = new();
        public Task<DataPage<int>> LoadPageAsync(DataPageRequest request, CancellationToken cancellationToken)
        { var completion = new TaskCompletionSource<DataPage<int>>(TaskCreationOptions.RunContinuationsAsynchronously); Calls.Enqueue((request, cancellationToken, completion)); return completion.Task; }
        internal void Complete(int total = 1000)
        { Assert.IsTrue(Calls.TryDequeue(out var call)); call.Completion.SetResult(new(total, Enumerable.Range(call.Request.StartIndex, Math.Min(call.Request.Count, Math.Max(0, total - call.Request.StartIndex))))); }
    }
    [TestMethod]
    public async Task GridCountWaitsForConfirmedTotalAndRejectsPlaceholderSnapshots()
    {
        var provider = new Provider();
        using var source = new PagedItemsSource<int>(provider, new InlineDispatcher(), 1000, 16, 2);
        using var grid = new DrawingDataGrid { ItemsSource = source };
        Assert.AreEqual(-1, grid.VisibleRowCount);
        Assert.ThrowsExactly<NotSupportedException>(() => grid.GetViewItemsSnapshot(1));
        var load = source.LoadPageAsync(0);
        provider.Complete();
        Assert.IsTrue(await load);
        Assert.AreEqual(1000, grid.VisibleRowCount);
        source.SetQuery();
        Assert.AreEqual(-1, grid.VisibleRowCount);
    }

    [TestMethod]
    public async Task DuplicateLoadsShareOneTaskAndIndicesNeverStartIo()
    {
        var provider = new Provider(); using var source = new PagedItemsSource<int>(provider, new InlineDispatcher(), 1000, 16, 2);
        Assert.IsNull(source[10]); Assert.AreEqual(0, provider.Calls.Count);
        var first = source.LoadPageAsync(10); Assert.AreSame(first, source.LoadPageAsync(11)); Assert.AreEqual(1, provider.Calls.Count);
        provider.Complete(); Assert.IsTrue(await first); Assert.AreEqual(10, source[10]); Assert.IsTrue(source.IsLoaded(10));
        Assert.Throws<NotSupportedException>(() => source.GetEnumerator());
    }
    [TestMethod]
    public async Task QueryAndDisposeCompleteRetiredTasksEvenWhenProviderIgnoresCancellation()
    {
        var provider = new Provider(); using var source = new PagedItemsSource<int>(provider, new InlineDispatcher(), 1000, 16, 2);
        var stale = source.LoadPageAsync(0); source.SetQuery(new[] { new DataSortDescriptor("id") });
        Assert.IsFalse(await stale); Assert.IsTrue(provider.Calls.TryPeek(out var call) && call.Token.IsCancellationRequested);
        provider.Complete(); await Task.Delay(10); Assert.AreEqual(0, source.CachedPageCount); Assert.AreEqual(0, source.Count);
        var disposed = source.LoadPageAsync(0); source.Dispose(); Assert.IsFalse(await disposed); provider.Complete();
    }
    [TestMethod]
    public async Task RapidViewportChangesBoundProviderConcurrencyAndCancelObsoleteWork()
    {
        var provider = new Provider(); using var source = new PagedItemsSource<int>(provider, new InlineDispatcher(), 1000, 16, 2, 2);
        for (var start = 0; start < 800; start += 16) source.RequestRange(start, 8);
        Assert.AreEqual(2, provider.Calls.Count, "A provider ignoring cancellation must still not start more than two requests.");
        Assert.IsTrue(provider.Calls.All(call => call.Token.IsCancellationRequested));
        provider.Complete(); provider.Complete();
        for (var attempt = 0; provider.Calls.Count == 0 && attempt < 100; attempt++) await Task.Delay(5);
        Assert.AreEqual(1, provider.Calls.Count, "Only the latest queued viewport can start.");
        var task = source.LoadPageAsync(784); provider.Complete(); Assert.IsTrue(await task); Assert.IsTrue(source.CachedPageCount <= 2); Assert.AreEqual(784, source[784]);
    }
    [TestMethod]
    public async Task ProviderErrorsAreRetryableAndCacheRemainsBounded()
    {
        var provider = new Provider(); using var source = new PagedItemsSource<int>(provider, new InlineDispatcher(), 1000, 16, 2);
        var failed = source.LoadPageAsync(0); Assert.IsTrue(provider.Calls.TryDequeue(out var call)); call.Completion.SetException(new InvalidOperationException("Offline"));
        Assert.IsFalse(await failed); Assert.IsNotNull(source.LoadError);
        for (var index = 0; index < 64; index += 16) { var loaded = source.LoadPageAsync(index); provider.Complete(); Assert.IsTrue(await loaded); }
        Assert.IsNull(source.LoadError); Assert.AreEqual(2, source.CachedPageCount); Assert.IsFalse(source.IsLoaded(0));
    }
    [TestMethod]
    public async Task InvalidRangesDoNotUnpinTheAcceptedViewportAndEmptyRangesRetirePendingLoads()
    {
        var provider = new Provider(); using var source = new PagedItemsSource<int>(provider, new InlineDispatcher(), 1000, 16, 2);
        source.RequestRange(0, 32);
        Assert.Throws<InvalidOperationException>(() => source.RequestRange(0, 64));
        Assert.Throws<InvalidOperationException>(() => source.LoadPageAsync(100));
        var first = source.LoadPageAsync(0); provider.Complete(); Assert.IsTrue(await first);
        source.RequestRange(2000, 5); Assert.IsTrue(provider.Calls.TryPeek(out var obsolete) && obsolete.Token.IsCancellationRequested);
        provider.Complete();
    }
    private sealed class ImmediateProvider : IAsyncIndexedDataSource<int>
    {
        public Task<DataPage<int>> LoadPageAsync(DataPageRequest request, CancellationToken cancellationToken)
        { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult(new DataPage<int>(40, Enumerable.Range(request.StartIndex, Math.Min(request.Count, Math.Max(0, 40 - request.StartIndex))))); }
    }
    [TestMethod]
    public async Task RemoteExportStreamsWithoutPollutingCacheAndHonorsCancellation()
    {
        using var source = new PagedItemsSource<int>(new ImmediateProvider(), new InlineDispatcher(), 40, 16, 2);
        var result = new List<int>(); await source.ExportAsync((page, _) => { result.AddRange(page); return Task.CompletedTask; });
        CollectionAssert.AreEqual(Enumerable.Range(0, 40).ToArray(), result.ToArray()); Assert.AreEqual(0, source.CachedPageCount);
        using var cancellation = new CancellationTokenSource();
        await Assert.ThrowsAsync<OperationCanceledException>(() => source.ExportAsync((page, _) => { cancellation.Cancel(); return Task.CompletedTask; }, cancellation.Token));
    }
    [TestMethod]
    public void RemoteGridRendersOnlyViewportAndRejectsLocalPlaceholderProjection()
    {
        using var source = new PagedItemsSource<int>(new ImmediateProvider(), new InlineDispatcher(), 40, 16, 1);
        using var mounted = new DrawingDataGridContractTests.Mounted(source, 2); var grid = mounted.Grid;
        grid.Columns[0].Binding = new DrawingDataGridValueAccessor<int, int>(row => row);
        Assert.IsTrue(source.CachedPageCount <= 2); Assert.AreEqual(40, grid.Rows.Count);
        Assert.Throws<InvalidOperationException>(() => grid.SetFilter(_ => true));
        Assert.Throws<InvalidOperationException>(() => grid.SortBy(grid.Columns[0]));
        grid.ScrollTo(0, double.MaxValue); Assert.IsTrue(source.IsLoaded(39)); Assert.IsNotNull(mounted.Part.FindCell(39, 0));
        grid.AutoRowHeight = true; source.RequestRange(0, 0); grid.ScrollTo(0, 0); Assert.IsTrue(source.IsLoaded(0));
    }
}
