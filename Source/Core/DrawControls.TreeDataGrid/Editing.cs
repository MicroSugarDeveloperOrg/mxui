using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingTreeDataGrid
{
    internal TreeGridColumnLayout ColumnLayout { get; } = new();

    private DrawingTreeDataGridCell? _editing;
    private DrawingTreeDataGridSource? _editingSource;
    private object? _editingModel;
    private object? _originalValue;
    private DrawingTreeDataGridIndexPath _editingPath;
    private DrawingTreeDataGridColumn? _editingColumn;
    private DrawingTreeDataGridBinding? _editingBinding;
    private IDisposable? _editorReservation;
    private bool _committing;
    private IDisposable? _editFocusLease;
    private DrawingTreeDataGridCellRenderer? _editingRenderer;
    internal DrawingTreeDataGridCell? EditingCell => _editing;
    internal int EditingRowIndex => _editing is null ? -1 : _active?.ModelIndexToRowIndex(_editingPath) ?? -1;

    internal bool CanEdit(int column, int row) => !IsDisposed && IsInputEnabled && Rows is { } rows && row >= 0 && row < rows.Count && _active is { } source && column >= 0 && column < source.Columns.Count && source.Columns[column].IsVisible && source.Columns[column].CanEdit;
    public bool BeginEdit(int columnIndex, int rowIndex)
    {
        EnsureSource();
        if (!CanEdit(columnIndex, rowIndex))
            return false;
        var outer = (TryGetCell(columnIndex, rowIndex) ?? TryGetRow(rowIndex)?.CellsPresenter?.BringIntoView(columnIndex)) as DrawingTreeDataGridCell;
        var cell = outer is DrawingTreeDataGridExpanderCell expander ? expander.InnerCell : outer;
        if (cell is null)
            return false;
        if (ReferenceEquals(_editing, cell))
            return true;
        if (!CommitEdit())
            return false;
        var source = _active!;
        var row = source.Rows[rowIndex];
        var column = source.Columns[columnIndex];
        _editing = cell;
        _editingSource = source;
        _editingPath = row.ModelIndexPath;
        _editingModel = row.Model;
        _editingColumn = column;
        _editingBinding = column.ValueBinding;
        _originalValue = column.Read(row.Model);
        try
        {
            (row.Model as IEditableObject)?.BeginEdit();
            if (!IsEditCurrent())
            {
                CancelEdit();
                return false;
            }

            cell.EditText = Convert.ToString(_originalValue, (column.ValueColumn as DrawingTreeDataGridTextColumn)?.Culture ?? CultureInfo.CurrentCulture) ?? string.Empty;
            var renderer = column.CellRenderer;
            if (!PreferCellTemplates && renderer is not null && renderer is not DrawingTreeDataGridTextCellRenderer)
            {
                var custom = renderer.CreateEditControl(_originalValue) ?? throw new InvalidOperationException("The cell renderer returned no editor.");
                if (custom.VisualParent is not null)
                    throw new InvalidOperationException("The editor is already attached.");
                _editingRenderer = renderer;
                cell.SetEditingControl(custom);
            }

            cell.SetError(null);
            cell.SetEditing(true);
            cell.FocusEditor();
            if (cell.EditingControl is null && cell is not DrawingTreeDataGridTemplateCell && DrawingTreeDataGridCell.FindEditor(cell)is null)
            {
                CancelEdit();
                return false;
            }

            if (DrawingTree.GetVisualRoot(cell)is DrawingScene scene)
            {
                var weak = new WeakReference<DrawingTreeDataGrid>(this);
                EventHandler? focus = null;
                focus = (_, _) =>
                {
                    if (!weak.TryGetTarget(out var owner))
                    {
                        scene.InputFocusChanged -= focus;
                        return;
                    }

                    if (owner._editing is { } active && scene.FocusedElement is { } focused && !DrawingInputOwnership.IsWithinIncludingPopups(focused, active))
                        owner.CommitEdit();
                };
                scene.InputFocusChanged += focus;
                _editFocusLease = new TreeGridLease(() => scene.InputFocusChanged -= focus);
            }

            if (DrawingTreeDataGridCell.FindEditor(cell)is { } editor)
                _editorReservation = editor.RegisterKeyReservation(key => _editing is not null && !key.IsComposing && key.Key == Key.Tab);
            RefreshCommands();
            return true;
        }
        catch
        {
            CancelEdit();
            throw;
        }
    }

    private bool IsEditCurrent() => _editing is not null && !_editing.IsDisposed && ReferenceEquals(_active, _editingSource) && _editingColumn is not null && _active?.Columns.Contains(_editingColumn) == true && _editingColumn.IsVisible && ReferenceEquals(_editingColumn.ValueBinding, _editingBinding) && _active.ModelIndexToRowIndex(_editingPath) >= 0 && _active.TryModel(_editingPath, out var model) && DrawingTreeDataGridSelectionModel.SameModel(model, _editingModel);
    internal void ValidateEdit()
    {
        if (_editing is not null && !IsEditCurrent())
            CancelEdit();
    }

    public bool CommitEdit()
    {
        if (_editing is not { } cell)
            return true;
        if (_committing || DrawingTreeDataGridCell.FindEditor(cell)?.EditingState?.Composition is not null)
            return false;
        if (!IsEditCurrent())
        {
            CancelEdit();
            return true;
        }

        _committing = true;
        try
        {
            var column = _editingColumn!;
            var model = _editingModel;
            if (_editingRenderer is { } renderer && cell.EditingControl is { } custom)
            {
                renderer.CommitEdit(custom);
                if (!IsEditCurrent())
                {
                    CancelEdit();
                    return true;
                }
            }
            else if (column.ValueBinding is { } binding)
            {
                if (!binding.TryParse(cell.EditText, (column.ValueColumn as DrawingTreeDataGridTextColumn)?.Culture ?? CultureInfo.CurrentCulture, out var value))
                {
                    cell.SetError("The value has an invalid format.");
                    return false;
                }

                if (!binding.TryWrite(model, value, out var writeError))
                {
                    cell.SetError(writeError!);
                    return false;
                }
                if (!IsEditCurrent())
                {
                    CancelEdit();
                    return true;
                }
            }

            if (model is INotifyDataErrorInfo { HasErrors: true })
            {
                cell.SetError("The row contains validation errors.");
                return false;
            }

            (model as IEditableObject)?.EndEdit();
            EndEditing();
            cell.RefreshValue();
            return true;
        }
        catch (Exception error)
        {
            if (ReferenceEquals(_editing, cell))
                cell.SetError(error.Message);
            return false;
        }
        finally
        {
            _committing = false;
        }
    }

    public bool CancelEdit()
    {
        if (_editing is not { } cell)
            return true;
        var model = _editingModel;
        var original = _originalValue;
        var column = _editingColumn;
        var restore = IsEditCurrent();
        EndEditing();
        try
        {
            if (model is IEditableObject editable)
                editable.CancelEdit();
            else if (restore && column?.ValueBinding is { CanWrite: true } binding && !Equals(binding.Read(model), original))
                binding.Write(model, original);
        }
        finally
        {
            if (!cell.IsDisposed)
                cell.RefreshValue();
        }

        return true;
    }

    private void EndEditing()
    {
        var cell = _editing;
        var scene = cell is null ? null : DrawingTree.GetVisualRoot(cell) as IDrawingScene;
        var restoreFocus = scene is { IsFocused: true, FocusedElement: { } focused } && cell is not null && DrawingInputOwnership.IsWithinIncludingPopups(focused, cell);
        _editing = null;
        _editingSource = null;
        _editingModel = null;
        _originalValue = null;
        _editingColumn = null;
        _editingBinding = null;
        _editingPath = default;
        _editingRenderer = null;
        var custom = cell?.EditingControl;
        _editorReservation?.Dispose();
        _editorReservation = null;
        _editFocusLease?.Dispose();
        _editFocusLease = null;
        if (cell is { IsDisposed: false })
        {
            cell.SetEditing(false);
            cell.SetEditingControl(null);
            cell.SetError(null);
        }

        custom?.Dispose();
        if (restoreFocus && !IsDisposed && ReferenceEquals(DrawingTree.GetVisualRoot(this), scene))
            Focus();
        RefreshCommands();
    }

    public DrawingControl? TryGetCell(int columnIndex, int rowIndex) => TryGetRow(rowIndex)?.TryGetCell(columnIndex);
    public DrawingTreeDataGridRow? TryGetRow(int rowIndex) => RowsPresenter?.TryGetElement(rowIndex) as DrawingTreeDataGridRow;
    public DrawingControl? BringRowIntoView(DrawingTreeDataGridIndexPath index, Rect? rect = null)
    {
        EnsureSource();
        if (_active is not { } source || !source.TryModel(index, out _))
            return null;
        for (var level = 1; level < index.Count; level++)
            source.Expand(index.Slice(0, level));
        return RowsPresenter?.BringIntoView(source.ModelIndexToRowIndex(index), rect);
    }

    internal void BringCellIntoView(int column, int row)
    {
        if (_active is not { } source || column < 0 || column >= source.Columns.Count || !source.Columns[column].IsVisible || row < 0 || row >= source.Rows.Count)
            return;
        BringRowIntoView(source.RowIndexToModelIndex(row));
        if (Scroll is { } scroll && column >= EffectiveFrozenColumnCount && column < ColumnLayout.Widths.Length)
            scroll.ScrollTo(ColumnOffsetIntoView(column, scroll.HorizontalOffset, scroll.ViewportWidth), scroll.VerticalOffset);
    }

    internal double ColumnOffsetIntoView(int column, double offset, double viewportWidth)
    {
        if (column < EffectiveFrozenColumnCount || column >= ColumnLayout.Widths.Length)
            return offset;
        var start = ColumnLayout.Offsets[column];
        var end = start + ColumnLayout.Widths[column];
        if (start < offset + ColumnLayout.FrozenWidth)
            offset = start - ColumnLayout.FrozenWidth;
        else if (end > offset + viewportWidth)
            offset = end - viewportWidth;
        return Math.Max(0, offset);
    }

    public static bool TryGetCell(DrawingControl control, out DrawingTreeDataGridCell? cell)
    {
        for (IDrawingElement? node = control; node is not null; node = node.VisualParent)
            if (node is DrawingTreeDataGridCell value && value.Owner is not null)
            {
                cell = value;
                return true;
            }

        cell = null;
        return false;
    }

    public static bool TryGetRow(DrawingControl control, out DrawingTreeDataGridRow? row)
    {
        for (IDrawingElement? node = control; node is not null; node = node.VisualParent)
            if (node is DrawingTreeDataGridRow value && value.Owner is not null)
            {
                row = value;
                return true;
            }

        row = null;
        return false;
    }

    public static bool TryGetRowModel<TModel>(DrawingControl control, out TModel? model)
    {
        if (TryGetRow(control, out var row) && row!.Model is TModel value)
        {
            model = value;
            return true;
        }

        model = default;
        return false;
    }
}
