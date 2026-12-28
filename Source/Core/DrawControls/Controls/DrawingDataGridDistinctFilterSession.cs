using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public sealed class DrawingDataGridDistinctFilterItem : INotifyPropertyChanged
{
    private DrawingDataGridDistinctFilterSession? _owner;
    private bool _checked;

    internal DrawingDataGridDistinctFilterItem(DrawingDataGridDistinctFilterSession owner, DistinctValue value)
    {
        _owner = owner;
        Key = value.Key;
        Label = value.Label;
        Count = value.Count;
        _checked = owner.Contains(Key);
    }

    public object? Key { get; }
    public string Label { get; }
    public long? Count { get; }
    public bool IsChecked
    {
        get => _checked;
        set { if (value != _checked) _owner?.Check(this, value); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Detach() => _owner = null;
    internal void Synchronize()
    {
        if (_owner is null || _checked == _owner.Contains(Key)) return;
        _checked = !_checked;
        PropertyChanged?.Invoke(this, new(nameof(IsChecked)));
    }
}

/// <summary>Draft owned by one column flyout. Only an apply or clear command changes the view.</summary>
public sealed partial class DrawingDataGridDistinctFilterSession : INotifyPropertyChanged
{
    // Preserve the observable collection identity and existing row indices. A Reset
    // would discard selection and measured extents on every append.
    private sealed class PageItems : ObservableCollection<DrawingDataGridDistinctFilterItem>
    {
        internal void Append(DrawingDataGridDistinctFilterSession session, int end)
        {
            int start = Count;
            if (start == end) return;
            CheckReentrancy();
            var revision = session._revision;
            var page = new DrawingDataGridDistinctFilterItem[end - start];
            for (int i = 0; i < page.Length; i++)
                page[i] = new(session, session._matches[start + i]);

            foreach (var item in page) Items.Add(item);
            OnPropertyChanged(new(nameof(Count)));
            if (revision != session._revision) return;
            OnPropertyChanged(new("Item[]"));
            if (revision != session._revision) return;
            OnCollectionChanged(new(NotifyCollectionChangedAction.Add, page, start));
        }
    }

    private DrawingDataGrid? _grid;
    private Action? _close;
    private readonly DistinctSearchBehavior _behavior;
    private readonly PageItems _items = new();
    private readonly List<DistinctValue> _matches = new();
    private readonly List<(Command Command, bool Enabled)> _commands = new();
    private HashSet<object?> _keys;
    private bool _exclude;
    private bool _committing;
    private bool _complete;
    private bool _ready;
    private bool _checkOnReady;
    private string _search = "";
    private string? _cursor;
    private long _revision;
    private CancellationTokenSource? _pending;
    private DistinctValueQuery? _failed;
    private bool? _all;
    private bool _any;

    public DrawingDataGridColumn Column { get; }
    /// <summary>Loaded distinct values. Each nonempty page raises one Add notification
    /// whose NewItems contains the entire page, starting at NewStartingIndex.</summary>
    public ReadOnlyObservableCollection<DrawingDataGridDistinctFilterItem> Values { get; }
    public bool IsBusy { get; private set; }
    public string? Error { get; private set; }
    public bool? AreAllMatchesChecked => _all;
    public string Search
    {
        get => _search;
        set
        {
            value ??= "";
            if (_grid is null || _search == value) return;
            _search = value;
            SearchChanged();
            Changed(nameof(Search));
        }
    }
    public ICommand LoadNextPage { get; }
    public ICommand Retry { get; }
    public ICommand SelectMatches { get; }
    public ICommand ClearMatches { get; }
    public ICommand SelectAll { get; }
    public ICommand ApplyMatches { get; }
    public ICommand ApplySelection { get; }
    public ICommand ClearFilter { get; }
    public ICommand Cancel { get; }
    public event PropertyChangedEventHandler? PropertyChanged;

    internal DrawingDataGridDistinctFilterSession(DrawingDataGrid grid, DrawingDataGridColumn column, Action close)
    {
        _grid = grid;
        Column = column;
        _behavior = grid.DistinctSearchBehavior;
        _close = close;
        Values = new(_items);
        var rule = grid.ColumnFilters.FirstOrDefault(f => f.Column == column);
        _exclude = rule?.Values is null || rule.ExcludeValues;
        _keys = new(rule?.Values ?? Array.Empty<object?>(), column.DistinctEqualityComparer);
        LoadNextPage = Bind(Next, () => Ready && _cursor is not null);
        Retry = Bind(() => Read(_failed!), () => Valid && !IsBusy && _failed is not null);
        SelectMatches = Bind(() => Mark(true), () => Ready && _complete && _matches.Count > 0);
        ClearMatches = Bind(() => Mark(false), () => Ready && _complete && _any);
        SelectAll = Bind(() => { _exclude = true; _keys.Clear(); Synchronize(); }, () => Ready);
        ApplyMatches = Bind(() => Apply(true), () => Ready && _complete);
        ApplySelection = Bind(() => Apply(false), () => Ready);
        ClearFilter = Bind(() => Commit(null), () => Valid && _grid!.ColumnFilters.Any(f => f.Column == Column));
        Cancel = Bind(Close, () => _grid is not null);
    }

    private bool Valid => _grid is { IsDisposed: false, IsInputEnabled: true, CanUserFilterColumns: true } grid &&
        Column.CanUserFilter && Column.Binding is not null && grid.Columns.Contains(Column);
    private bool Ready => Valid && _ready && !IsBusy && Error is null;
    private ICommand Bind(Action execute, Func<bool> enabled)
    {
        var command = new Command(() => { if (enabled()) execute(); }, enabled);
        _commands.Add((command, enabled()));
        return command;
    }
    private void Changed(string name) => PropertyChanged?.Invoke(this, new(name));
    internal void UpdateCommands()
    {
        for (int i = 0; i < _commands.Count; i++)
        {
            var (command, previous) = _commands[i];
            var enabled = command.CanExecute(null);
            if (enabled == previous) continue;
            _commands[i] = (command, enabled);
            command.RaiseCanExecuteChanged();
        }
    }
    internal bool Contains(object? key) => _keys.Contains(key) != _exclude;
    private void Set(object? key, bool check)
    {
        if (check == _exclude) _keys.Remove(key);
        else _keys.Add(key);
    }
    internal void Check(DrawingDataGridDistinctFilterItem item, bool check)
    {
        Set(item.Key, check);
        item.Synchronize();
        UpdateSelection();
    }
    private void Mark(bool check)
    {
        foreach (var value in _matches) Set(value.Key, check);
        Synchronize();
    }
    private void Synchronize()
    {
        foreach (var item in _items.ToArray()) item.Synchronize();
        UpdateSelection();
    }
    private void UpdateSelection()
    {
        var selected = _complete ? _matches.Count(v => Contains(v.Key)) : 0;
        _any = selected > 0;
        bool? all = !_complete ? null : !_any ? false : selected == _matches.Count ? true : null;
        if (_all != all) { _all = all; Changed(nameof(AreAllMatchesChecked)); }
        UpdateCommands();
    }
    private void Apply(bool matchesOnly)
    {
        bool exclude = !matchesOnly && _exclude;
        var keys = matchesOnly ? _matches.Where(v => Contains(v.Key)).Select(v => v.Key).ToArray() : _keys.ToArray();
        bool clear = exclude ? keys.Length == 0 :
            _complete && _search.Length == 0 && _all == true && _grid!.DistinctScope != DistinctValueScope.CurrentResult &&
            (!_exclude || _keys.Count == 0);
        Commit(clear ? null : DrawingDataGridColumnFilter.FromValues(Column, keys, exclude));
    }
    private void Commit(DrawingDataGridColumnFilter? filter)
    {
        var grid = _grid!;
        try { _committing = true; grid.SetColumnFilter(Column, filter); }
        finally { _committing = false; }
        Close();
    }

    private void ResetItems()
    {
        foreach (var item in _items) item.Detach();
        _items.Clear();
        _matches.Clear();
        _cursor = null;
        _complete = _ready = false;
    }
    internal void Close() => _close?.Invoke();
    internal void End()
    {
        if (_grid is not { } grid) return;
        _grid = null;
        _close = null;
        grid.EndDistinct(this);
        UpdateCommands();
        CancelPending();
        _failed = _query = null;
        _index = null;
        _keys.Clear();
        ResetItems();
        State(false, null);
    }
    private void CancelPending()
    {
        _revision++;
        var pending = _pending;
        _pending = null;
        if (pending is not null) { pending.Cancel(); pending.Dispose(); }
    }
    private void State(bool busy, string? error)
    {
        var changedBusy = busy != IsBusy;
        var changedError = error != Error;
        IsBusy = busy;
        Error = error;
        if (changedBusy) Changed(nameof(IsBusy));
        if (changedError) Changed(nameof(Error));
        UpdateSelection();
    }
}
