using System.Diagnostics;
using System.Globalization;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingDataGridDistinctFilterSession
{
    // Refresh advances the input revision; local search never invalidates that revision.
    private DistinctValue[]? _index;
    private void SearchChanged()
    {
        bool check = _behavior == DistinctSearchBehavior.CheckMatches;
        if (_grid?.DistinctValueSource is not null || _failed is not null || _query is null)
        {
            Refresh(check);
            return;
        }
        _checkOnReady = check;
        if (_index is null) return; // The in-flight scan will publish the latest search.
        CancelPending();
        var revision = _revision;
        ResetItems();
        if (_grid is not null && revision == _revision)
            Read(_query with { Search = Search, Revision = revision });
    }

    private IEnumerable<int> LocalQuery(DrawingDataGrid grid, DistinctValueQuery query, CancellationToken token, bool slice)
    {
        if (_index is null)
            foreach (var step in Index(grid, query, token, slice)) yield return step;
        if (token.IsCancellationRequested || _index is not { } index) yield break;

        // Search may change while indexing. Once the index is available each new
        // search cancels only this pass, keeping the stable ordering intact.
        var culture = DrawingControlText.SourceFor(grid)?.FormattingCulture ?? CultureInfo.CurrentCulture;
        var search = Search;
        var watch = Stopwatch.StartNew();
        int start = 0;
        for (int i = 0; i < index.Length; i++)
        {
            if (slice && index.Length > 1024 && (i - start >= 1024 || watch.ElapsedMilliseconds >= 2))
            {
                yield return i;
                start = i;
                watch.Restart();
            }
            if (token.IsCancellationRequested) yield break;
            if (culture.CompareInfo.IndexOf(index[i].Label, search, CompareOptions.IgnoreCase) >= 0)
                _matches.Add(index[i]);
        }
    }

    internal void Refresh(bool checkMatches = false)
    {
        if (_committing || _grid is not { } grid) return;
        if (!Valid || grid.ItemsSource is IAsyncIndexedItems) { Close(); return; }
        _index = null;
        CancelPending();
        ResetItems();
        if (_grid is null) return;
        _checkOnReady = checkMatches;
        if (!ReferenceEquals(_keys.Comparer, Column.DistinctEqualityComparer ?? EqualityComparer<object?>.Default))
            _keys = new(_keys, Column.DistinctEqualityComparer);
        var filters = grid.ColumnFilters.Where(f => grid.DistinctScope == DistinctValueScope.CurrentResult ||
            grid.DistinctScope == DistinctValueScope.OtherColumns && f.Column != Column).ToArray();
        Read(new(Column, Array.AsReadOnly(filters), grid.DistinctScope, Search, grid.DistinctPageSize, null, _revision));
    }

    private void Next()
    {
        if (_grid!.DistinctValueSource is null) PublishLocalPage();
        else Read(_query! with { Cursor = _cursor });
    }

    private DistinctValueQuery? _query;
    private void Read(DistinctValueQuery query)
    {
        if (_grid is not { } grid) return;
        _query = query;
        _failed = null;
        var pending = _pending = new CancellationTokenSource();
        var token = pending.Token;
        State(true, null);
        if (token.IsCancellationRequested) return;
        if (grid.DistinctValueSource is { } source)
        {
            _ = Fetch(source, query, token);
            return;
        }
        var post = MxuiDispatcherBase.CaptureBackgroundPost(grid.FilterDispatcher);
        var work = LocalQuery(grid, query, token, post is not null).GetEnumerator();
        // A custom dispatcher may execute even its fallback Post inline. Drain such
        // slices iteratively without adding a stack frame for every 256 rows.
        bool posting = false, inline = false;
        void Resume()
        {
            if (posting) inline = true;
            else Step();
        }
        void Step()
        {
            try
            {
                while (!token.IsCancellationRequested && work.MoveNext())
                {
                    inline = false;
                    posting = true;
                    post!(Resume);
                    posting = false;
                    if (!inline) return;
                }
                work.Dispose();
                if (token.IsCancellationRequested) return;
                _complete = true;
                PublishLocalPage();
            }
            catch (Exception error)
            {
                work.Dispose();
                if (!token.IsCancellationRequested) Fail(query, error);
            }
        }
        Step();
    }

    private void PublishLocalPage()
    {
        int end = Math.Min(_items.Count + _query!.PageSize, _matches.Count);
        var revision = _revision;
        _items.Append(this, end);
        if (revision != _revision) return;
        _cursor = end < _matches.Count ? end.ToString(CultureInfo.InvariantCulture) : null;
        Finish();
    }

    private async Task Fetch(IDistinctValueSource source, DistinctValueQuery query, CancellationToken token)
    {
        var dispatcher = _grid?.FilterDispatcher;
        DistinctValuePage? page = null;
        Exception? failure = null;
        try { page = await source.ReadAsync(query, token); }
        catch (Exception e) { failure = e; }
        if (token.IsCancellationRequested) return;
        void Publish()
        {
            if (token.IsCancellationRequested || _grid is null || query.Revision != _revision) return;
            if (failure is not null) { Fail(query, failure); return; }
            if (page is null || page.Revision != query.Revision)
            {
                Fail(query, new InvalidOperationException("Distinct page revision mismatch."));
                return;
            }
            foreach (var value in page.Values)
            {
                if (token.IsCancellationRequested) return;
                _matches.Add(value);
            }
            if (token.IsCancellationRequested) return;
            _items.Append(this, _matches.Count);
            if (token.IsCancellationRequested) return;
            _cursor = page.NextCursor;
            _complete = _cursor is null;
            Finish();
        }
        if (dispatcher?.IsInvokeRequired == true) await dispatcher.InvokeAsync(Publish);
        else Publish();
    }

    private void Finish()
    {
        _pending?.Dispose();
        _pending = null;
        _ready = true;
        if (_checkOnReady && _complete) Mark(true);
        _checkOnReady = false;
        State(false, null);
    }

    private void Fail(DistinctValueQuery query, Exception error)
    {
        _pending?.Dispose();
        _pending = null;
        _failed = query;
        State(false, error.Message);
    }

    private IEnumerable<int> Index(DrawingDataGrid grid, DistinctValueQuery query, CancellationToken token, bool slice)
    {
        var binding = Column.Binding!;
        var groups = new Dictionary<object, int>(new KeyComparer(_keys.Comparer));
        var types = new Dictionary<Type, int>();
        var values = new List<DistinctValue>();
        var counts = new List<long>();
        var culture = DrawingControlText.SourceFor(grid)?.FormattingCulture ?? CultureInfo.CurrentCulture;
        var rows = grid.DistinctRows;
        var watch = Stopwatch.StartNew();
        int start = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (slice && (i - start >= 256 || watch.ElapsedMilliseconds >= 2))
            {
                yield return i;
                start = i;
                watch.Restart();
            }
            if (token.IsCancellationRequested) yield break;
            var row = rows[i];
            if (grid.Filter?.Invoke(row) == false) continue;
            int j = 0;
            while (j < query.Filters.Count && query.Filters[j].Matches(row)) j++;
            if (j != query.Filters.Count) continue;
            var key = binding.Read(row);
            if (groups.TryGetValue(key ?? NullKey, out var position))
            {
                counts[position]++;
                continue;
            }
            groups.Add(key ?? NullKey, values.Count);
            if (key is not null && !types.ContainsKey(key.GetType())) types.Add(key.GetType(), types.Count);
            string label = key is null || key is "" ? DrawingControlText.Get(grid, "Filter.Blanks") :
                Column.DistinctLabel?.Invoke(key) ?? binding.Format(key, Column.StringFormat, culture);
            values.Add(new(key, label, null));
            counts.Add(1);
        }
        // Changing the column comparer refreshes the session and cancels this index.
        var comparer = Column.DistinctComparer;
        int Compare(object? a, object? b)
        {
            if (comparer is not null) return comparer.Compare(a, b);
            if (a is null) return b is null ? 0 : 1;
            if (b is null) return -1;
            if (a is string x && b is string y) return string.CompareOrdinal(x, y);
            if (a.GetType() != b.GetType()) return types[a.GetType()].CompareTo(types[b.GetType()]);
            return a is IComparable comparable ? comparable.CompareTo(b) : 0;
        }
        var ordered = new DistinctValue[values.Count];
        bool sorted = true;
        start = 0;
        watch.Restart();
        for (int i = 0; i < ordered.Length; i++)
        {
            if (slice && (i - start >= 1024 || watch.ElapsedMilliseconds >= 2))
            {
                yield return i;
                start = i;
                watch.Restart();
            }
            if (token.IsCancellationRequested) yield break;
            ordered[i] = values[i] with { Count = counts[i] };
            if (sorted && i > 0 && Compare(ordered[i - 1].Key, ordered[i].Key) > 0) sorted = false;
        }

        if (!sorted)
        {
            // Bottom-up merge can yield even inside the final run. Prefer the
            // left item on ties to preserve first occurrence, just like OrderBy.
            int n = ordered.Length;
            var buffer = new DistinctValue[n];
            // Avoid reading the clock on every ordinal comparison. User code
            // (including IComparable) still gets a budget check on every move.
            bool ordinal = comparer is null && types.Count == 1 && types.ContainsKey(typeof(string));
            int moves = 0;
            for (int width = 1; width < n; width += Math.Min(width, n - width))
            {
                for (int left = 0; left < n;)
                {
                    int middle = left + Math.Min(width, n - left);
                    int end = middle + Math.Min(width, n - middle);
                    int x = left, y = middle;
                    for (int k = left; k < end; k++)
                    {
                        if (slice && (++moves >= 8192 ||
                            ((!ordinal || (moves & 63) == 0) && watch.ElapsedMilliseconds >= 2)))
                        {
                            yield return k;
                            moves = 0;
                            watch.Restart();
                        }
                        if (token.IsCancellationRequested) yield break;
                        buffer[k] = y == end || (x < middle && Compare(ordered[x].Key, ordered[y].Key) <= 0)
                            ? ordered[x++] : ordered[y++];
                    }
                    left = end;
                }
                (ordered, buffer) = (buffer, ordered);
            }
        }
        if (!token.IsCancellationRequested) _index = ordered;
    }

    private static readonly object NullKey = new();
    private sealed class KeyComparer(IEqualityComparer<object?> comparer) : IEqualityComparer<object>
    {
        public new bool Equals(object? x, object? y) => comparer.Equals(x == NullKey ? null : x, y == NullKey ? null : y);
        public int GetHashCode(object obj) => obj == NullKey ? 0 : comparer.GetHashCode(obj);
    }
}
