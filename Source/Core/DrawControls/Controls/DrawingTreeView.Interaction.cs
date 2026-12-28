using System.Collections;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTreeView
{
    public static readonly BindableProperty<DrawingTreeView, SelectionMode> SelectionModeProperty =
        BindableProperty<DrawingTreeView, SelectionMode>.Create(nameof(SelectionMode), SelectionMode.Single,
            validateValue: static (_, value) => ((int)value & ~7) == 0,
            propertyChanged: static (tree, _, _) => { tree.NormalizeTreeSelection(); tree.SynchronizeSelection(); });
    public SelectionMode SelectionMode { get => GetValue(SelectionModeProperty); set => SetValue(SelectionModeProperty, value); }
    public static readonly BindableProperty<DrawingTreeView, bool> IsReorderEnabledProperty = BindableProperty<DrawingTreeView, bool>.Create(nameof(IsReorderEnabled), false);
    public bool IsReorderEnabled { get => GetValue(IsReorderEnabledProperty); set => SetValue(IsReorderEnabledProperty, value); }
    private readonly List<Row> _selectedRows = new();
    private bool _publishingSelection;
    private bool _movingItem;
    public IReadOnlyList<object?> SelectedItems => _selectedRows.Select(row => row.Item).ToArray();
    public bool IsItemSelected(object? item) => _selectedRows.Any(row => ReferenceEquals(row.Item, item));
    public event EventHandler<DrawingTreeMoveEventArgs>? ItemMoving;
    public event EventHandler<DrawingTreeMoveEventArgs>? ItemMoved;
    private void PrimarySelectionChanged()
    {
        if (_publishingSelection) return;
        var selected = _rows.FirstOrDefault(row => ReferenceEquals(row.Item, SelectedItem)) ??
            _selectedRows.FirstOrDefault(row => ReferenceEquals(row.Item, SelectedItem)) ?? SemanticRows.FirstOrDefault(row => ReferenceEquals(row.Item, SelectedItem));
        _keyboardRow = _rows.FirstOrDefault(row => ReferenceEquals(row.Item, SelectedItem));
        _selectedRows.Clear(); if (selected is not null) _selectedRows.Add(selected);
    }
    private void NormalizeTreeSelection()
    {
        if ((SelectionMode & SelectionMode.Multiple) == 0 && _selectedRows.Count > 1) PrimarySelectionChanged();
        if ((SelectionMode & SelectionMode.AlwaysSelected) != 0 && _selectedRows.Count == 0 && _rows.Count > 0)
        { _selectedRows.Add(_rows[0]); PublishSelection(_rows[0].Item); }
    }
    private bool PathExists(Row path)
    {
        for (Row? row = path; row is not null; row = row.Parent)
            if (SourceOf(row) is not { } source || !source.Cast<object?>().Any(item => ReferenceEquals(item, row.Item))) return false;
        return true;
    }
    private void PruneSelection()
    {
        _selectedRows.RemoveAll(row => !PathExists(row));
        for (var i = 0; i < _selectedRows.Count; i++)
            _selectedRows[i] = _rows.FirstOrDefault(row => ReferenceEquals(row.Item, _selectedRows[i].Item)) ?? _selectedRows[i];
    }
    private void ApplyListSelection()
    {
        _presenter?.SynchronizeSelection();
    }
    private void PublishSelection(object? primary)
    {
        var old = SelectedItem; _publishingSelection = true;
        try { SelectedItem = primary; SynchronizeSelection(); }
        finally { _publishingSelection = false; }
        if (ReferenceEquals(old, primary)) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
    public void SelectItem(object? item, bool extend = false, bool toggle = false)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingTreeView));
        var index = _rows.FindIndex(row => ReferenceEquals(row.Item, item));
        if (index < 0) throw new ArgumentException("The item must be a visible tree row.", nameof(item));
        _keyboardRow = _rows[index];
        var wasSelected = IsItemSelected(item);
        var multiple = (SelectionMode & SelectionMode.Multiple) != 0;
        toggle |= (SelectionMode & SelectionMode.Toggle) != 0;
        if (!multiple || !extend && !toggle) _selectedRows.Clear();
        if (extend && multiple)
        {
            var anchor = _rows.FindIndex(row => ReferenceEquals(row.Item, SelectedItem));
            if (anchor < 0) anchor = index;
            for (var i = Math.Min(anchor, index); i <= Math.Max(anchor, index); i++) if (IsSemanticRowEnabled(_rows[i]) && !IsItemSelected(_rows[i].Item)) _selectedRows.Add(_rows[i]);
        }
        else if (toggle && wasSelected && ((SelectionMode & SelectionMode.AlwaysSelected) == 0 || _selectedRows.Count > 1)) _selectedRows.RemoveAll(row => ReferenceEquals(row.Item, item));
        else if (!IsItemSelected(item)) _selectedRows.Add(_rows[index]);
        PublishSelection(IsItemSelected(item) ? item : _selectedRows.LastOrDefault()?.Item);
    }
    /// <summary>Moves borrowed model/node data only. Both sources must be mutable IList instances.</summary>
    public bool TryMoveItem(object item, object? newParent, int index)
        => TryMoveOccurrence(item, newParent, index);
    private bool TryMoveOccurrence(object item, object? newParent, int index, Row? occurrence = null, Row? parentOccurrence = null)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingTreeView));
        if (_rebuilding || _movingItem) return false;
        _movingItem = true;
        try { return MoveItemCore(item, newParent, index, occurrence, parentOccurrence); }
        finally { _movingItem = false; }
    }
    private bool MoveItemCore(object item, object? newParent, int index, Row? occurrence, Row? parentOccurrence)
    {
        var row = occurrence ?? _rows.FirstOrDefault(row => ReferenceEquals(row.Item, item)) ?? _selectedRows.FirstOrDefault(row => ReferenceEquals(row.Item, item));
        if (row is null) return false;
        var parent = newParent is null ? null : parentOccurrence ?? _rows.FirstOrDefault(row => ReferenceEquals(row.Item, newParent));
        if (newParent is not null && parent is null) return false;
        for (var ancestor = parent; ancestor is not null; ancestor = ancestor.Parent) if (ReferenceEquals(ancestor.Item, item)) return false;
        if (SourceOf(row) is not IList source || (newParent is null ? ItemsSource ?? Items : ChildrenOf(newParent)) is not IList target ||
            source.IsReadOnly || source.IsFixedSize || target.IsReadOnly || target.IsFixedSize || index < 0 || index > target.Count) return false;
        var args = new DrawingTreeMoveEventArgs(item, row.Parent?.Item, newParent, index);
        ItemMoving?.Invoke(this, args);
        if (args.Cancel || IsDisposed || !PathExists(row) || parent is not null && !PathExists(parent) || index > target.Count) return false;
        if (occurrence is not null && (!_rows.Contains(occurrence) || row.SourceIndex < 0 || row.SourceIndex >= source.Count ||
                !ReferenceEquals(source[row.SourceIndex], item)) ||
            parentOccurrence is not null && !_rows.Contains(parentOccurrence)) return false;
        // The veto callback may legitimately reorder the source before permitting this move.
        if (!ReferenceEquals(SourceOf(row), source) || !ReferenceEquals(newParent is null ? ItemsSource ?? Items : ChildrenOf(newParent), target) ||
            source.IsReadOnly || source.IsFixedSize || target.IsReadOnly || target.IsFixedSize) return false;
        var oldIndex = occurrence is not null ? row.SourceIndex :
            source.Cast<object?>().Select((value, i) => (value, i)).First(pair => ReferenceEquals(pair.value, item)).i;
        using var update = DrawingUpdates.Begin(this);
        _rebuilding = true;
        try
        {
            source.RemoveAt(oldIndex);
            if (ReferenceEquals(source, target) && oldIndex < index) index--;
            try { target.Insert(index, item); }
            catch { source.Insert(oldIndex, item); throw; }
            var replacement = new Row(item, parent, parent is null ? 0 : parent.Depth + 1, row.HasChildren) { SourceIndex = index };
            Row Rebase(Row path) => ReferenceEquals(path.Item, item) ? replacement : path.Parent is null ? path :
                new Row(path.Item, Rebase(path.Parent), path.Depth, path.HasChildren) { SourceIndex = path.SourceIndex };
            for (var i = 0; i < _selectedRows.Count; i++) _selectedRows[i] = Rebase(_selectedRows[i]);
            if (_selectedPath is not null) _selectedPath = Rebase(_selectedPath);
        }
        finally { _rebuilding = false; RefreshItems(); }
        ItemMoved?.Invoke(this, args); return true;
    }
    private bool DropRow(Row occurrence, DrawingRoutedPointerEventArgs args)
    {
        if (!IsInputEnabled || !IsVisible || !IsReorderEnabled || _treeContext is not { IsActive: true } context ||
            _presenter?.ItemsViewport is not { IsDisposed: false } viewport ||
            !IsActiveViewport(viewport) || !DrawingInputOwnership.IsWithin(args.OriginalSource, viewport) ||
            args.GetPosition(viewport) is not Point point) return false;
        var projection = context.Revision;
        if (!viewport.TryHitItem(point, out var hit) || projection != context.Revision ||
            hit.Revision != viewport.PresentationRevision || hit.Index < 0 || hit.Index >= _rows.Count ||
            double.IsNaN(hit.Bounds.Top) || double.IsInfinity(hit.Bounds.Top) ||
            double.IsNaN(hit.Bounds.Height) || double.IsInfinity(hit.Bounds.Height) || hit.Bounds.Height <= 0 ||
            !hit.Bounds.Contains(point.X, point.Y)) return false;
        var target = _rows[hit.Index]; var fraction = (point.Y - hit.Bounds.Top) / hit.Bounds.Height;
        if (fraction > .25 && fraction < .75 && target.Item is { } parentItem && ChildrenOf(parentItem) is IList children)
            return TryMoveOccurrence(occurrence.Item!, parentItem, children.Count, occurrence, target);
        if (SourceOf(target) is not IList source) return false;
        var index = target.SourceIndex;
        if (index < 0 || index >= source.Count || !ReferenceEquals(source[index], target.Item)) return false;
        return TryMoveOccurrence(occurrence.Item!, target.Parent?.Item, index + (fraction >= .5 ? 1 : 0), occurrence, target.Parent);
    }
    private bool IsActiveViewport(IDrawingItemsViewport viewport)
    {
        if (!viewport.IsInputEnabled) return false;
        for (IDrawingElement? current = viewport; current is not null; current = current.VisualParent)
        {
            if (current.IsDisposed || !current.IsVisible) return false;
            if (ReferenceEquals(current, this)) return true;
        }
        return false;
    }
}
