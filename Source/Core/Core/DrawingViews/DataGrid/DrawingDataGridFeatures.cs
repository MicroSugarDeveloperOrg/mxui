using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Grouping uses an explicit accessor; no runtime member discovery.</summary>
public sealed class DrawingDataGridGroupDescription
{
    public IDrawingDataGridValueAccessor Binding { get; }
    public string? Header { get; }
    public DrawingDataGridGroupDescription(IDrawingDataGridValueAccessor binding, string? header = null)
    { Binding = binding ?? throw new ArgumentNullException(nameof(binding)); Header = header; }
}

public sealed class DrawingDataGridGroup : BindableObject
{
    public static readonly BindableProperty<DrawingDataGridGroup, bool> IsExpandedProperty =
        BindableProperty<DrawingDataGridGroup, bool>.Create(nameof(IsExpanded), true);
    public bool IsExpanded { get => GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }
    public object? Key { get; }
    public string? Header { get; }
    public int Level { get; }
    public int StartRowIndex { get; internal set; }
    public int RowCount { get; internal set; }
    public IReadOnlyList<DrawingDataGridGroup> Children { get; internal set; } = Array.Empty<DrawingDataGridGroup>();
    public DrawingDataGridGroup? Parent { get; internal set; }
    internal DrawingDataGridGroup(object? key, string? header, int level) { Key = key; Header = header; Level = level; }
}

/// <summary>An editor template receives this draft, never the live model. Commit uses the column accessor.</summary>
public sealed class DrawingDataGridEditContext : BindableObject
{
    public static readonly BindableProperty<DrawingDataGridEditContext, string> TextProperty =
        BindableProperty<DrawingDataGridEditContext, string>.Create(nameof(Text), "", defaultBindingMode: BindingMode.TwoWay);
    public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public object? Item { get; }
    public object? OriginalValue { get; }
    public DrawingDataGridColumn Column { get; }
    public int RowIndex { get; }
    public DrawingDataGridEditContext(object? item, object? originalValue, DrawingDataGridColumn column, int rowIndex, string text)
    { Item = item; OriginalValue = originalValue; Column = column; RowIndex = rowIndex; Text = text; }
}

public sealed class DrawingDataGridCellEditEventArgs : EventArgs
{
    public DrawingDataGridEditContext Context { get; }
    public IDrawingElement? Editor { get; }
    public bool IsCommit { get; }
    public bool Cancel { get; set; }
    public DrawingDataGridCellEditEventArgs(DrawingDataGridEditContext context, IDrawingElement? editor = null, bool isCommit = false)
    { Context = context; Editor = editor; IsCommit = isCommit; }
}

public enum DrawingDataGridSelectionUnit { Row, Cell }

public readonly struct DrawingDataGridCellRange : IEquatable<DrawingDataGridCellRange>
{
    public int FirstRow { get; }
    public int LastRow { get; }
    public int FirstColumn { get; }
    public int LastColumn { get; }
    public DrawingDataGridCellRange(int row, int column, int endRow, int endColumn)
    {
        if (row < 0 || column < 0 || endRow < 0 || endColumn < 0) throw new ArgumentOutOfRangeException(nameof(row));
        FirstRow = Math.Min(row, endRow); LastRow = Math.Max(row, endRow);
        FirstColumn = Math.Min(column, endColumn); LastColumn = Math.Max(column, endColumn);
    }
    public bool Contains(int row, int column) => row >= FirstRow && row <= LastRow && column >= FirstColumn && column <= LastColumn;
    public bool Equals(DrawingDataGridCellRange other) => FirstRow == other.FirstRow && LastRow == other.LastRow && FirstColumn == other.FirstColumn && LastColumn == other.LastColumn;
    public override bool Equals(object? other) => other is DrawingDataGridCellRange range && Equals(range);
    public override int GetHashCode() => FirstRow ^ LastRow ^ FirstColumn ^ LastColumn;
}

public sealed class DrawingDataGridColumnReorderingEventArgs : EventArgs
{
    public DrawingDataGridColumn Column { get; }
    public int OldIndex { get; }
    public int NewIndex { get; }
    public bool Cancel { get; set; }
    public DrawingDataGridColumnReorderingEventArgs(DrawingDataGridColumn column, int oldIndex, int newIndex)
    { Column = column; OldIndex = oldIndex; NewIndex = newIndex; }
}

public sealed class DrawingDataGridPasteResult
{
    public int AppliedCellCount { get; }
    public int FailedRow { get; }
    public int FailedColumn { get; }
    public string? Error { get; }
    public bool Success => Error is null;
    public DrawingDataGridPasteResult(int appliedCellCount, int failedRow = -1, int failedColumn = -1, string? error = null)
    { AppliedCellCount = appliedCellCount; FailedRow = failedRow; FailedColumn = failedColumn; Error = error; }
}
