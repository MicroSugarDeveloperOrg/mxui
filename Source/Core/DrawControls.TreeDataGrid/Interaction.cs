using System.ComponentModel;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingTreeDataGrid
{
    private DrawingTreeDataGridCellIndex _lastTap = new(-1, default);
    private long _lastTapTime;
    private int _currentColumn;
    internal bool CanSort(DrawingTreeDataGridColumn column) => (column.CanUserSort ?? EffectiveCanSort) && _active is { IsDisposed: false } source && source.Columns.Contains(column);
    internal void CycleSort(DrawingTreeDataGridColumn column)
    {
        if (!CanSort(column) || !CommitEdit())
            return;
        if (column.SortDirection == ListSortDirection.Descending && (column.AllowTriStateSorting ?? EffectiveTriState))
            _active?.ClearSort(column);
        else
            _active?.SortBy(column, column.SortDirection == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending);
    }

    public bool ResizeColumn(DrawingTreeDataGridColumn column, double width)
    {
        if (!IsInputEnabled || _active?.Columns.Contains(column) != true || !(column.CanUserResize ?? EffectiveCanResize) || double.IsNaN(width) || double.IsInfinity(width))
            return false;
        column.Width = new GridLength(TreeGridColumnLayout.Clamp(column, width));
        Synchronize();
        return true;
    }

    public bool MoveColumn(int oldIndex, int newIndex)
    {
        EnsureSource();
        if (_active is not { } source || oldIndex < 0 || newIndex < 0 || oldIndex >= source.Columns.Count || newIndex >= source.Columns.Count)
            return false;
        var column = source.Columns[oldIndex];
        if (!(column.CanUserReorder ?? EffectiveCanReorder) || !CommitEdit())
            return false;
        var args = new DrawingTreeDataGridColumnReorderingEventArgs(column, oldIndex, newIndex);
        var version = source.Version;
        ColumnReordering?.Invoke(this, args);
        if (args.Cancel || !ReferenceEquals(source, _active) || source.Version != version)
            return false;
        // Declarative columns are the persistent owner of an automatic source.
        // Moving that source's copy alone loses the order on ItemsSource replacement.
        Columns.Move(oldIndex, newIndex);
        ColumnReordered?.Invoke(this, new(column, oldIndex, newIndex));
        return true;
    }

    internal void CellPressed(DrawingTreeDataGridCell cell, PointerEventArgs pointer, bool wasSelected)
    {
        _currentColumn = cell.ColumnIndex;
        var now = (MxuiApplication.Timestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency);
        var index = cell.Index;
        var doubleTap = _lastTap == index && now - _lastTapTime <= 500;
        _lastTap = index;
        _lastTapTime = now;
        var gestures = cell.Column?.BeginEditGestures ?? DrawingTreeDataGridBeginEditGestures.None;
        if ((gestures & DrawingTreeDataGridBeginEditGestures.WhenSelected) != 0 && !wasSelected)
            return;
        if (doubleTap && (gestures & DrawingTreeDataGridBeginEditGestures.DoubleTap) != 0 || (gestures & DrawingTreeDataGridBeginEditGestures.Tap) != 0)
            BeginEdit(cell.ColumnIndex, cell.RowIndex);
    }

    internal void DrawnCellPressed(int columnIndex, int rowIndex, DrawingTreeDataGridIndexPath path, PointerEventArgs pointer, bool wasSelected)
    {
        _currentColumn = columnIndex;
        var now = MxuiApplication.Timestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency;
        var index = new DrawingTreeDataGridCellIndex(columnIndex, path);
        var twice = _lastTap == index && now - _lastTapTime <= 500;
        _lastTap = index;
        _lastTapTime = now;
        var gestures = _active!.Columns[columnIndex].BeginEditGestures;
        if ((gestures & DrawingTreeDataGridBeginEditGestures.WhenSelected) != 0 && !wasSelected)
            return;
        if (twice && (gestures & DrawingTreeDataGridBeginEditGestures.DoubleTap) != 0 || (gestures & DrawingTreeDataGridBeginEditGestures.Tap) != 0)
            BeginEdit(columnIndex, rowIndex);
    }

    public event EventHandler<DrawingSelectionRequestedEventArgs>? SelectionRequested;
    internal bool RequestPosition(int column, DrawingTreeDataGridIndexPath path, ModifierKeys modifiers, DrawingSelectionAction action)
    {
        if (_active is not { IsDisposed: false } source) return false;
        var revision = source.Version;
        var index = source.ModelIndexToRowIndex(path);
        if (index < 0 || index >= source.Rows.Count) return false;
        var request = new DrawingSelectionRequestedEventArgs(action, modifiers, source.Rows[index].Model, index,
            source.ModelIndexToRowIndex(SelectedIndex), column);
        SelectionRequested?.Invoke(this, request);
        if (request.Cancel || request.Handled || IsDisposed || !IsInputEnabled ||
            !ReferenceEquals(source, _active) || source.IsDisposed || revision != source.Version) return false;
        if (request.Action == DrawingSelectionAction.SelectAll) Selection?.SelectAll();
        else if (request.Action != DrawingSelectionAction.MoveCurrent)
            Select(column, path, request.Action is DrawingSelectionAction.Extend or DrawingSelectionAction.AppendRange,
                request.Action is DrawingSelectionAction.Toggle or DrawingSelectionAction.AppendRange);
        return true;
    }

    private static void RegisterNavigation()
    {
        SelectionKeyBindings.Register<DrawingTreeDataGrid>(new SelectionKeyBindings.Entry[]
        {
            new(Key.Left, DrawingListBox.MoveLeftCommand, SelectionKeyBindings.Any),
            new(Key.Right, DrawingListBox.MoveRightCommand, SelectionKeyBindings.Any),
            new(Key.Up, DrawingListBox.MoveUpCommand, SelectionKeyBindings.Any),
            new(Key.Down, DrawingListBox.MoveDownCommand, SelectionKeyBindings.Any),
            new(Key.Home, DrawingListBox.MoveFirstCommand, SelectionKeyBindings.Any),
            new(Key.End, DrawingListBox.MoveLastCommand, SelectionKeyBindings.Any),
            new(Key.PageUp, DrawingListBox.PageUpCommand, SelectionKeyBindings.Any),
            new(Key.PageDown, DrawingListBox.PageDownCommand, SelectionKeyBindings.Any),
            new(Key.Enter, DrawingListBox.AcceptCommand, SelectionKeyBindings.Any),
            new(Key.Escape, DrawingDataGrid.CancelEditCommand, SelectionKeyBindings.Any),
            new(Key.Tab, DrawingDataGrid.AdvanceCellCommand, SelectionKeyBindings.Any),
            new(Key.F2, DrawingDataGrid.BeginEditCommand, SelectionKeyBindings.Any),
            new(Key.A, DrawingListBox.SelectAllCommand, GestureModifiers.Shift | GestureModifiers.Alt, GestureModifiers.Primary)
        }, static (grid, key, _) => grid.DispatchKey(key), static (_, _, _, _) => true);
    }

    private void DispatchKey(KeyEventArgs key)
    {
        if (Selection is IDrawingTreeDataGridSelectionInteraction interaction)
        {
            interaction.OnPreviewKeyDown(this, key);
            if (!key.Handled) interaction.OnKeyDown(this, key);
        }
        else key.Handled = HandleGridKey(key);
    }

    private void InitializeInteraction()
    {
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.KeyDown, (_, args) =>
        {
            if (!args.Handled && args.Key.IsTextInputReserved && _editing is not null &&
                args.Key.Key is Key.Enter or Key.Tab or Key.Escape)
                args.Handled = TryInvokeInputBinding(args.Key, true, this);
        });
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.KeyUp, (_, args) =>
        {
            if (Selection is IDrawingTreeDataGridSelectionInteraction interaction)
                interaction.OnKeyUp(this, args.Key);
            args.Handled |= args.Key.Handled;
        });
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerMoved, (_, args) => (Selection as IDrawingTreeDataGridSelectionInteraction)?.OnPointerMoved(this, args));
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, (_, args) => (Selection as IDrawingTreeDataGridSelectionInteraction)?.OnPointerReleased(this, args));
    }

    public void OnTextComposition(TextCompositionEventArgs e)
    {
    }

    public void OnTextInput(TextInputEventArgs args)
    {
        if (Selection is IDrawingTreeDataGridSelectionInteraction interaction)
            interaction.OnTextInput(this, args);
        else
            HandleGridText(args);
    }

    internal void HandleGridText(TextInputEventArgs args)
    {
        if (args.Handled || _editing is not null || args.Action != TextInputAction.Insert || string.IsNullOrEmpty(args.Text) || !IsInputEnabled)
            return;
        var row = _active?.ModelIndexToRowIndex(SelectedIndex) ?? -1;
        if (_active is { } source && _currentColumn >= 0 && _currentColumn < source.Columns.Count && (source.Columns[_currentColumn].BeginEditGestures & DrawingTreeDataGridBeginEditGestures.TextInput) != 0 && BeginEdit(_currentColumn, row))
        {
            _editing!.EditText = args.Text;
            args.Handled = true;
        }
        else
            SearchText(args.Text);
    }

    internal bool HandleGridKey(KeyEventArgs key)
    {
        if (Rows is not { Count: > 0 } rows || _active is not { } source)
            return false;
        if (_editing is not null)
        {
            if (DrawingTreeDataGridCell.FindEditor(_editing)?.EditingState?.Composition is not null)
                return false;
            if (SelectionKeyBindings.ActionKey(key) == Key.Escape)
                return CancelEdit();
            if (SelectionKeyBindings.ActionKey(key) == Key.Enter)
                return CommitEdit();
            if (SelectionKeyBindings.ActionKey(key) == Key.Tab)
            {
                var row = EditingRowIndex;
                var column = _editing.ColumnIndex;
                if (!CommitEdit())
                    return true;
                return MoveEditable(row, column, (key.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
            }

            return false;
        }

        var current = Math.Max(0, source.ModelIndexToRowIndex(SelectedIndex));
        if (SelectionKeyBindings.ActionKey(key) == Key.F2)
            return BeginEdit(_currentColumn, current);
        if (SelectionKeyBindings.ActionKey(key) == Key.A)
        {
            RequestPosition(_currentColumn, rows[current].ModelIndexPath, key.Modifiers, DrawingSelectionAction.SelectAll);
            return true;
        }

        if (SelectionKeyBindings.ActionKey(key) is Key.Left or Key.Right)
        {
            var path = rows[current].ModelIndexPath;
            var expand = SelectionKeyBindings.ActionKey(key) == Key.Right;
            if (source.IsHierarchical && _currentColumn == source.Columns.IndexOf(source.Expander!))
            {
                if (expand && !source.IsExpanded(path))
                {
                    ExpandFromInput(path);
                    return true;
                }

                if (!expand && source.IsExpanded(path))
                {
                    source.Collapse(path);
                    return true;
                }

                if (!expand && path.Count > 1)
                {
                    if (!RequestPosition(_currentColumn, path.Slice(0, path.Count - 1), key.Modifiers, DrawingSelectionAction.Replace)) return true;
                    BringRowIntoView(SelectedIndex);
                    return true;
                }
            }

            var next = _currentColumn + (expand ? 1 : -1);
            while (next >= 0 && next < source.Columns.Count && !source.Columns[next].IsVisible)
                next += expand ? 1 : -1;
            if (next < 0 || next >= source.Columns.Count) next = _currentColumn;
            if (!RequestPosition(next, rows[current].ModelIndexPath, key.Modifiers,
                (key.Modifiers & ModifierKeys.Shift) != 0 ? DrawingSelectionAction.Extend : DrawingSelectionAction.Replace)) return true;
            _currentColumn = next;
            BringCellIntoView(_currentColumn, current);
            return true;
        }

        var target = SelectionKeyBindings.ActionKey(key) switch
        {
            Key.Up => current - 1,
            Key.Down => current + 1,
            Key.Home => 0,
            Key.End => rows.Count - 1,
            Key.PageUp => current - Math.Max(1, (int)((Scroll?.ViewportHeight ?? 32) / Math.Max(1, RowsPresenter?.EstimatedRowHeight ?? 32))),
            Key.PageDown => current + Math.Max(1, (int)((Scroll?.ViewportHeight ?? 32) / Math.Max(1, RowsPresenter?.EstimatedRowHeight ?? 32))),
            _ => -1
        };
        if (target < 0 && SelectionKeyBindings.ActionKey(key) != Key.Up && SelectionKeyBindings.ActionKey(key) != Key.PageUp)
            return false;
        target = Math.Max(0, Math.Min(rows.Count - 1, target));
        if (!RequestPosition(_currentColumn, rows[target].ModelIndexPath, key.Modifiers,
            (key.Modifiers & ModifierKeys.Shift) != 0 ? DrawingSelectionAction.Extend : DrawingSelectionAction.Replace)) return true;
        BringRowIntoView(SelectedIndex);
        return true;
    }

    private bool MoveEditable(int row, int column, int direction)
    {
        if (_active is not { } source || source.Columns.Count == 0)
            return false;
        var total = (long)source.Rows.Count * source.Columns.Count;
        var position = (long)row * source.Columns.Count + column;
        for (var i = position + direction; i >= 0 && i < total; i += direction)
        {
            var r = (int)(i / source.Columns.Count);
            var c = (int)(i % source.Columns.Count);
            if (!CanEdit(c, r))
                continue;
            _currentColumn = c;
            Select(c, source.Rows[r].ModelIndexPath, false, false);
            BringCellIntoView(c, r);
            if (BeginEdit(c, r))
                return true;
        }

        Focus();
        return false;
    }

    private string _search = string.Empty;
    private long _searchTime;
    private void SearchText(string text)
    {
        if (_active is not { } source)
            return;
        var now = (MxuiApplication.Timestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency);
        _search = now - _searchTime < 1000 ? _search + text : text;
        _searchTime = now;
        var columns = source.Columns.Where(c => c.ValueColumn is DrawingTreeDataGridTextColumn { IsTextSearchEnabled: true } || c.ValueColumn is DrawingTreeDataGridTemplateColumn { TextSearchBinding: not null }).ToArray();
        var start = source.ModelIndexToRowIndex(SelectedIndex);
        for (var offset = 1; offset <= source.Rows.Count; offset++)
        {
            var row = source.Rows[(Math.Max(-1, start) + offset) % source.Rows.Count];
            foreach (var column in columns)
            {
                var value = column.ValueColumn is DrawingTreeDataGridTemplateColumn template ? template.TextSearchBinding?.Read(row.Model) : column.Read(row.Model);
                if (Convert.ToString(value)?.StartsWith(_search, StringComparison.CurrentCultureIgnoreCase) == true)
                {
                    Select(source.Columns.IndexOf(column), row.ModelIndexPath, false, false);
                    BringRowIntoView(row.ModelIndexPath);
                    return;
                }
            }
        }
    }
}
