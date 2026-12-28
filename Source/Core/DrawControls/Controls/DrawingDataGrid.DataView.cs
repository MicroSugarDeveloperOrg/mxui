using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGrid
{
    public Predicate<object?>? Filter { get; private set; }
    public IReadOnlyList<DrawingDataGridGroupDescription> GroupDescriptions { get; private set; } = Array.Empty<DrawingDataGridGroupDescription>();
    public IReadOnlyList<DrawingDataGridGroup> Groups => _pagedItems is not null ? HasCurrentPageGrouping ? _pageGroups : Array.Empty<DrawingDataGridGroup>() : _view?.Groups ?? Array.Empty<DrawingDataGridGroup>();
    private readonly Dictionary<DrawingDataGridGroup, IDisposable> _observedGroups = new();
    public void SetFilter(Predicate<object?>? filter) => ConfigureView(filter, GroupDescriptions.ToArray());
    public void GroupBy(IEnumerable<DrawingDataGridGroupDescription> descriptions)
    {
        if (descriptions is null) throw new ArgumentNullException(nameof(descriptions));
        var groups = descriptions.ToArray();
        if (groups.Length > 16 || groups.Any(group => group is null)) throw new ArgumentException("At most sixteen non-null grouping descriptions are supported.", nameof(descriptions));
        _groupDeclarationsPending = false;
        ConfigureView(Filter, groups);
    }
    public void ConfigureView(Predicate<object?>? filter, IEnumerable<DrawingDataGridGroupDescription>? groups)
    {
        var declarations = groups?.ToArray() ?? Array.Empty<DrawingDataGridGroupDescription>();
        if (declarations.Length > 16 || declarations.Any(group => group is null)) throw new ArgumentException("At most sixteen non-null grouping descriptions are supported.", nameof(groups));
        ConfigureViewCore(filter, declarations);
    }
    private void ConfigureViewCore(Predicate<object?>? filter, DrawingDataGridGroupDescription[] groups, DrawingDataGridColumnFilter[]? columnFilters = null)
    {
        if (IsDisposed) return;
        var rules = columnFilters ?? ColumnFilters.ToArray();
        if (ItemsSource is IAsyncIndexedItems)
        {
            if (filter is not null || groups.Length > 0 || rules.Length > 0) throw new InvalidOperationException("Use the provider query for remote filtering/grouping; local projection cannot enumerate paged placeholders.");
            // The paged view is already unprojected. Rebuilding an empty local projection
            // would emit Reset and incorrectly retire the provider's current metadata.
            return;
        }
        if (IsRowEditing && !CancelRowEdit()) return;
        CancelEdit(); using var update = DrawingUpdates.Begin(this);
        var selected = SelectedIndexes.Select(index => _view?.SourceIndex(index) ?? index).ToArray();
        var current = CurrentRowIndex < 0 ? -1 : _view?.SourceIndex(CurrentRowIndex) ?? CurrentRowIndex;
        void Publish() { Filter = filter; GroupDescriptions = Array.AsReadOnly(groups); ColumnFilters = Array.AsReadOnly(rules); }
        if (_view is not null) _view.Configure(ComposeFilter(filter, rules), groups, Publish); else Publish();
        ObserveGroups(); RestoreSourceSelection(selected);
        if (_view?.ViewIndex(current) is int index && index >= 0) MoveSelectionCursor(index);
        InvalidateRowLayout(); RaisePropertyChanged(nameof(Filter)); RaisePropertyChanged(nameof(GroupDescriptions)); RaisePropertyChanged(nameof(Groups));
        RaisePropertyChanged(nameof(ColumnFilters)); _part?.Refresh();
    }
    private void ObserveGroups()
    {
        foreach (var subscription in _observedGroups.Values) subscription.Dispose();
        _observedGroups.Clear();
        void Observe(IEnumerable<DrawingDataGridGroup> groups)
        {
            foreach (var group in groups)
            {
                _observedGroups.Add(group, new DrawingWeakPropertySubscription<DrawingDataGrid>(group, this,
                    static (grid, sender, args, _) => grid.GroupChanged(sender, args)));
                Observe(group.Children);
            }
        }
        Observe(Groups);
    }
    private void GroupChanged(object? sender, PropertyChangedEventArgs args)
    { if (args.PropertyName == nameof(DrawingDataGridGroup.IsExpanded)) { CancelEdit(); InvalidateRowLayout(); } }
    public void SetGroupExpanded(DrawingDataGridGroup group, bool expanded)
    { if (!_observedGroups.ContainsKey(group)) throw new ArgumentException("The group is not in this grid.", nameof(group)); group.IsExpanded = expanded; }
    public void SetGroupsExpanded(IEnumerable<DrawingDataGridGroup> groups, bool expanded)
    {
        if (groups is null) throw new ArgumentNullException(nameof(groups));
        var targets = groups.ToArray(); if (targets.Any(group => !_observedGroups.ContainsKey(group))) throw new ArgumentException("All groups must belong to this grid.", nameof(groups));
        using var update = BeginRowLayoutUpdate();
        using var sceneUpdate = DrawingUpdates.Begin(this);
        foreach (var group in targets) group.IsExpanded = expanded;
    }
    internal void ExpandRowGroups(int row)
    {
        using var update = BeginRowLayoutUpdate();
        foreach (var group in _observedGroups.Keys)
            if (row >= group.StartRowIndex && row < group.StartRowIndex + group.RowCount && !group.IsExpanded) group.IsExpanded = true;
    }
}
