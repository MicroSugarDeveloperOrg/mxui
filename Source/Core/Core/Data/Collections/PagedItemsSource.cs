using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

namespace MicroSugar.Mxui;

public sealed class DataSortDescriptor
{
    public string Key { get; }
    public ListSortDirection Direction { get; }
    public DataSortDescriptor(string key, ListSortDirection direction = ListSortDirection.Ascending)
    { if (string.IsNullOrWhiteSpace(key) || direction is not (ListSortDirection.Ascending or ListSortDirection.Descending)) throw new ArgumentException("A sort key and valid direction are required."); Key = key; Direction = direction; }
}
public sealed class DataFilterDescriptor
{
    public string Key { get; }
    public string Operator { get; }
    public object? Value { get; }
    public DataFilterDescriptor(string key, string @operator, object? value)
    { Key = key ?? throw new ArgumentNullException(nameof(key)); Operator = @operator ?? throw new ArgumentNullException(nameof(@operator)); Value = value; }
}
public sealed class DataPageRequest
{
    public int StartIndex { get; }
    public int Count { get; }
    public IReadOnlyList<DataSortDescriptor> Sorts { get; }
    public IReadOnlyList<DataFilterDescriptor> Filters { get; }
    public string? SnapshotVersion { get; }
    public DataPageRequest(int startIndex, int count, IEnumerable<DataSortDescriptor>? sorts = null, IEnumerable<DataFilterDescriptor>? filters = null)
        : this(startIndex, count, sorts, filters, null) { }
    public DataPageRequest(int startIndex, int count, IEnumerable<DataSortDescriptor>? sorts, IEnumerable<DataFilterDescriptor>? filters, string? snapshotVersion)
    { if (startIndex < 0 || count <= 0) throw new ArgumentOutOfRangeException(nameof(startIndex)); StartIndex = startIndex; Count = count; Sorts = Array.AsReadOnly(sorts?.ToArray() ?? Array.Empty<DataSortDescriptor>()); Filters = Array.AsReadOnly(filters?.ToArray() ?? Array.Empty<DataFilterDescriptor>()); SnapshotVersion = snapshotVersion; }
}
public sealed class DataPage<T>
{
    public int TotalCount { get; }
    public IReadOnlyList<T> Items { get; }
    /// <summary>Provider snapshot token. Null means best-effort consistency; equal counts alone cannot prove a stable dataset.</summary>
    public string? Version { get; }
    public DataPage(int totalCount, IEnumerable<T> items) : this(totalCount, items, null) { }
    public DataPage(int totalCount, IEnumerable<T> items, string? version)
    { if (totalCount < 0) throw new ArgumentOutOfRangeException(nameof(totalCount)); TotalCount = totalCount; Items = Array.AsReadOnly((items ?? throw new ArgumentNullException(nameof(items))).ToArray()); Version = version; }
}
public interface IAsyncIndexedDataSource<T>
{
    Task<DataPage<T>> LoadPageAsync(DataPageRequest request, CancellationToken cancellationToken);
}
public sealed class DataPageLoadedEventArgs : EventArgs
{
    public int StartIndex { get; }
    public int Count { get; }
    public DataPageLoadedEventArgs(int startIndex, int count) { StartIndex = startIndex; Count = count; }
}
internal interface IConfirmedPageCount { int ConfirmedCount { get; } }

/// <summary>Shared indexed paging; reading an index never starts I/O or enumerates the source.</summary>
public interface IAsyncIndexedItems : IList
{
    event EventHandler<DataPageLoadedEventArgs>? PageLoaded;
    void RequestRange(int startIndex, int count);
    bool IsLoaded(int index);
}
/// <summary>Optional disjoint viewport demands, including an offscreen merged-cell anchor.</summary>
public interface IAsyncIndexedRanges : IAsyncIndexedItems
{
    long QueryVersion { get; }
    void RequestRanges(IReadOnlyList<DataIndexRange> ranges);
}
/// <summary>Optional complete query stream, independent of the bounded viewport cache.</summary>
public interface IAsyncIndexedExportSource
{
    Task ExportAllAsync(Func<int, IReadOnlyList<object?>, CancellationToken, Task> writePage,
        CancellationToken cancellationToken = default, bool requireSnapshotVersion = false);
}
public readonly struct DataIndexRange
{
    public int StartIndex { get; }
    public int Count { get; }
    public DataIndexRange(int startIndex, int count)
    { if (startIndex < 0 || count < 0 || (long)startIndex + count > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(startIndex)); StartIndex = startIndex; Count = count; }
}
/// <summary>UI-thread owned bounded cache. The caller owns/disposes it, not a consuming control.
/// Server queries are explicit; Sorts/Filters are provider keys, never runtime CLR member paths.</summary>
public sealed class PagedItemsSource<T> : IConfirmedPageCount, IAsyncIndexedRanges, IAsyncIndexedExportSource, INotifyCollectionChanged, INotifyPropertyChanged, IDisposable
{
    private readonly IAsyncIndexedDataSource<T> _source;
    private readonly IMxuiDispatcher _dispatcher;
    private readonly Dictionary<int, IReadOnlyList<T>> _pages = new();
    private readonly LinkedList<int> _lru = new();
    private sealed class Pending(CancellationToken token, bool viewport)
    {
        internal readonly CancellationTokenSource Cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        internal readonly TaskCompletionSource<bool> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Viewport = viewport;
        internal void Retire() { Cancellation.Cancel(); Completion.TrySetResult(false); }
    }
    private readonly Dictionary<int, Pending> _loading = new();
    private readonly SemaphoreSlim _concurrency;
    private readonly HashSet<int> _requested = new();
    private CancellationTokenSource _cancellation = new();
    private long _generation;
    private bool _disposed;
    private DataSortDescriptor[] _sorts = Array.Empty<DataSortDescriptor>();
    private DataFilterDescriptor[] _filters = Array.Empty<DataFilterDescriptor>();
    public long QueryVersion => _generation;
    public int PageSize { get; }
    public int MaximumCachedPages { get; }
    public int MaximumConcurrentLoads { get; }
    public int CachedPageCount => _pages.Count;
    private bool _confirmed;
    int IConfirmedPageCount.ConfirmedCount => _confirmed ? Count : -1;
    public int Count { get; private set; }
    public bool IsLoading => _loading.Count > 0;
    public Exception? LoadError { get; private set; }
    public event EventHandler<DataPageLoadedEventArgs>? PageLoaded;
    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;
    public PagedItemsSource(IAsyncIndexedDataSource<T> source, IMxuiDispatcher dispatcher, int initialCount = 0, int pageSize = 128, int maximumCachedPages = 8, int maximumConcurrentLoads = 2)
    {
        if (initialCount < 0 || pageSize <= 0 || maximumCachedPages <= 0 || maximumConcurrentLoads <= 0) throw new ArgumentOutOfRangeException(nameof(initialCount));
        _source = source ?? throw new ArgumentNullException(nameof(source)); _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        Count = initialCount; PageSize = pageSize; MaximumCachedPages = maximumCachedPages;
        MaximumConcurrentLoads = maximumConcurrentLoads; _concurrency = new(maximumConcurrentLoads);
    }
    private void Check() { if (_disposed) throw new ObjectDisposedException(nameof(PagedItemsSource<T>)); if (_dispatcher.IsInvokeRequired) throw new InvalidOperationException("The paged cache must be used on its UI dispatcher."); }
    public object? this[int index]
    {
        get { Check(); if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index)); var page = index / PageSize; if (!_pages.TryGetValue(page, out var items)) return null; var offset = index % PageSize; return offset < items.Count ? items[offset] : null; }
        set => throw new NotSupportedException();
    }
    public bool IsLoaded(int index) => !_disposed && index >= 0 && index < Count && _pages.TryGetValue(index / PageSize, out var page) && index % PageSize < page.Count;
    public void RequestRange(int startIndex, int count)
    {
        Check();
        if (count <= 0 || startIndex >= Count || (long)startIndex + count <= 0)
        { RequestRanges(Array.Empty<DataIndexRange>()); return; }
        var start = Math.Max(0, startIndex);
        RequestRanges(new[] { new DataIndexRange(start, (int)(Math.Min(Count, (long)startIndex + count) - start)) });
    }
    public void RequestRanges(IReadOnlyList<DataIndexRange> ranges)
    {
        Check(); if (ranges is null) throw new ArgumentNullException(nameof(ranges));
        if (ranges.Count > 4097) throw new ArgumentException("Too many indexed demands.", nameof(ranges));
        var wanted = new HashSet<int>();
        foreach (var range in ranges)
        {
            if (range.Count <= 0 || Count == 0 || range.StartIndex >= Count) continue;
            var first = range.StartIndex / PageSize;
            var last = (int)(Math.Min(Count, (long)range.StartIndex + range.Count) - 1) / PageSize;
            if (last - first + 1 > MaximumCachedPages) throw new InvalidOperationException("The requested viewport exceeds the configured page cache; increase its capacity.");
            for (var page = first; page <= last; page++)
                if (wanted.Add(page) && wanted.Count > MaximumCachedPages)
                    throw new InvalidOperationException("The viewport and its anchors exceed the configured page cache; increase its capacity.");
        }
        var wasLoading = IsLoading;
        _requested.Clear(); foreach (var page in wanted) _requested.Add(page);
        RetireViewportRequests(); Trim();
        foreach (var page in _requested.ToArray()) _ = RequestPage(page, viewport: true);
        if (wasLoading && !IsLoading) PropertyChanged?.Invoke(this, new(nameof(IsLoading)));
    }
    private void RetireViewportRequests()
    {
        foreach (var pair in _loading.Where(pair => pair.Value.Viewport && !_requested.Contains(pair.Key)).ToArray())
        { _loading.Remove(pair.Key); pair.Value.Retire(); }
    }
    public Task<bool> LoadPageAsync(int index)
    {
        Check(); if (index < 0 || Count > 0 && index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
        var page = index / PageSize;
        if (!_pages.ContainsKey(page) && !_requested.Contains(page) && _requested.Count >= MaximumCachedPages)
            throw new InvalidOperationException("The viewport pins the entire cache. Move or release its requested range before loading an offscreen page.");
        return RequestPage(page, viewport: false);
    }
    private Task<bool> RequestPage(int page, bool viewport)
    {
        if (_pages.ContainsKey(page)) { Touch(page); return Task.FromResult(true); }
        if (_loading.TryGetValue(page, out var pending)) { if (!viewport) pending.Viewport = false; return pending.Completion.Task; }
        pending = new(_cancellation.Token, viewport);
        _loading.Add(page, pending); if (_loading.Count == 1) PropertyChanged?.Invoke(this, new(nameof(IsLoading)));
        _ = Load(page, _generation, pending, _sorts, _filters); return pending.Completion.Task;
    }
    private async Task Load(int page, long generation, Pending pending, DataSortDescriptor[] sorts, DataFilterDescriptor[] filters)
    {
        var token = pending.Cancellation.Token; var completion = pending.Completion;
        var entered = false;
        try
        {
            await _concurrency.WaitAsync(token).ConfigureAwait(false); entered = true;
            token.ThrowIfCancellationRequested();
            var start = checked(page * PageSize);
            var result = await _source.LoadPageAsync(new(start, PageSize, sorts, filters), token).ConfigureAwait(false);
            if (result.Items.Count > PageSize || result.Items.Count != Math.Min(PageSize, Math.Max(0, result.TotalCount - start))) throw new InvalidOperationException("The provider returned an incomplete or oversized page.");
            await _dispatcher.InvokeAsync(() =>
            {
                if (_disposed || generation != _generation || token.IsCancellationRequested || !_loading.TryGetValue(page, out var current) || !ReferenceEquals(current, pending)) { completion.TrySetResult(false); return; }
                _loading.Remove(page); _pages[page] = result.Items; Touch(page); Trim(); LoadError = null;
                _confirmed = true; var changed = Count != result.TotalCount; Count = result.TotalCount;
                if (changed) CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
                PageLoaded?.Invoke(this, new(start, result.Items.Count)); Notify(); completion.TrySetResult(_pages.ContainsKey(page));
            }).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            try { await _dispatcher.InvokeAsync(() => { if (!_disposed && generation == _generation && _loading.TryGetValue(page, out var current) && ReferenceEquals(current, pending)) { _loading.Remove(page); if (error is not OperationCanceledException) LoadError = error; Notify(); } }).ConfigureAwait(false); }
            catch { /* A disposed application dispatcher cannot publish a retired request. */ }
            completion.TrySetResult(false);
        }
        finally { if (entered) _concurrency.Release(); pending.Cancellation.Dispose(); }
    }
    private void Notify() { PropertyChanged?.Invoke(this, new(nameof(IsLoading))); PropertyChanged?.Invoke(this, new(nameof(LoadError))); PropertyChanged?.Invoke(this, new(nameof(Count))); }
    private void Touch(int page) { _lru.Remove(page); _lru.AddLast(page); }
    /// <summary>Stream a provider query without filling the viewport cache. The callback runs
    /// off the UI dispatcher and must not access controls; marshal progress explicitly.</summary>
    public Task ExportAsync(Func<IReadOnlyList<T>, CancellationToken, Task> writePage, CancellationToken cancellationToken = default)
    {
        Check(); if (writePage is null) throw new ArgumentNullException(nameof(writePage));
        var sorts = _sorts; var filters = _filters; var queryToken = _cancellation.Token;
        return Task.Run(() => ExportQuery((_, page, token) => writePage(page, token), sorts, filters, queryToken, cancellationToken, false), cancellationToken);
    }
    public Task ExportAllAsync(Func<int, IReadOnlyList<object?>, CancellationToken, Task> writePage, CancellationToken cancellationToken = default, bool requireSnapshotVersion = false)
    {
        Check(); if (writePage is null) throw new ArgumentNullException(nameof(writePage));
        var sorts = _sorts; var filters = _filters; var queryToken = _cancellation.Token;
        return Task.Run(() => ExportQuery((start, page, token) => writePage(start, Array.AsReadOnly(page.Select(item => (object?)item).ToArray()), token),
            sorts, filters, queryToken, cancellationToken, requireSnapshotVersion), cancellationToken);
    }
    private async Task ExportQuery(Func<int, IReadOnlyList<T>, CancellationToken, Task> writePage, DataSortDescriptor[] sorts, DataFilterDescriptor[] filters, CancellationToken queryToken, CancellationToken callerToken, bool requireSnapshotVersion)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(queryToken, callerToken);
        var token = cancellation.Token; int? total = null; string? version = null;
        for (var start = 0; total is null || start < total;)
        {
            token.ThrowIfCancellationRequested();
            DataPage<T> result;
            await _concurrency.WaitAsync(token).ConfigureAwait(false);
            try { result = await _source.LoadPageAsync(new(start, PageSize, sorts, filters, version), token).ConfigureAwait(false); }
            finally { _concurrency.Release(); }
            token.ThrowIfCancellationRequested();
            if (total is not null && total != result.TotalCount || result.Items.Count != Math.Min(PageSize, Math.Max(0, result.TotalCount - start)))
                throw new InvalidOperationException("The exported provider query changed or returned an incomplete page.");
            if (total is not null && !StringComparer.Ordinal.Equals(version, result.Version) || requireSnapshotVersion && string.IsNullOrEmpty(result.Version))
                throw new InvalidOperationException("The provider snapshot changed or has no required snapshot version.");
            version = result.Version;
            total = result.TotalCount;
            if (result.Items.Count > 0) await writePage(start, result.Items, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            start = checked(start + result.Items.Count);
        }
    }
    private void Trim()
    {
        for (var node = _lru.First; _pages.Count > MaximumCachedPages && node is not null;)
        { var next = node.Next; if (!_requested.Contains(node.Value)) { _pages.Remove(node.Value); _lru.Remove(node); } node = next; }
    }
    public void SetQuery(IEnumerable<DataSortDescriptor>? sorts = null, IEnumerable<DataFilterDescriptor>? filters = null)
    {
        Check(); var nextSorts = sorts?.ToArray() ?? Array.Empty<DataSortDescriptor>(); var nextFilters = filters?.ToArray() ?? Array.Empty<DataFilterDescriptor>();
        if (nextSorts.Any(sort => sort is null) || nextFilters.Any(filter => filter is null)) throw new ArgumentException("Query descriptions cannot be null.");
        RetireAll(); _cancellation = new(); _pages.Clear(); _lru.Clear(); _requested.Clear();
        _sorts = nextSorts; _filters = nextFilters; LoadError = null; _confirmed = false; Count = 0;
        CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset)); Notify();
    }
    public void Dispose()
    { if (_disposed) return; Check(); _disposed = true; RetireAll(); _pages.Clear(); _lru.Clear(); _requested.Clear(); PageLoaded = null; CollectionChanged = null; PropertyChanged = null; }
    private void RetireAll()
    { _generation++; foreach (var pending in _loading.Values.ToArray()) pending.Completion.TrySetResult(false); _loading.Clear(); _cancellation.Cancel(); _cancellation.Dispose(); }
    public bool IsReadOnly => true; public bool IsFixedSize => true; public bool IsSynchronized => false; public object SyncRoot => this;
    public IEnumerator GetEnumerator() => throw new NotSupportedException("Use indexed paging, not whole-source enumeration.");
    public int Add(object? value) => throw new NotSupportedException(); public void Clear() => throw new NotSupportedException(); public bool Contains(object? value) => IndexOf(value) >= 0;
    public int IndexOf(object? value) { foreach (var page in _pages) for (var i = 0; i < page.Value.Count; i++) if (Equals(page.Value[i], value)) return page.Key * PageSize + i; return -1; }
    public void Insert(int index, object? value) => throw new NotSupportedException(); public void Remove(object? value) => throw new NotSupportedException(); public void RemoveAt(int index) => throw new NotSupportedException(); public void CopyTo(Array array, int index) => throw new NotSupportedException();
}
