using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace MicroSugar.Mxui.DrawControls;
[Flags]
public enum DrawingTreeDataGridBeginEditGestures
{
    None = 0,
    F2 = 1,
    Tap = 2,
    DoubleTap = 4,
    TextInput = 8,
    WhenSelected = 4096,
    Default = F2 | DoubleTap
}

[Flags]
public enum DrawingTreeDataGridSelectionMode
{
    None = 0,
    Row = 1,
    Cell = 2,
    Multiple = 16
}

[Flags]
public enum DrawingTreeDataGridGridLinesVisibility
{
    None = 0,
    Horizontal = 1,
    Vertical = 2,
    All = 3
}

public enum DrawingTreeDataGridRowDropPosition
{
    None,
    Before,
    After,
    Inside
}

/// <summary>Immutable source occurrence path. Empty is no selection, never the first row.</summary>
public readonly struct DrawingTreeDataGridIndexPath : IEquatable<DrawingTreeDataGridIndexPath>, IComparable<DrawingTreeDataGridIndexPath>, IReadOnlyList<int>
{
    public static readonly DrawingTreeDataGridIndexPath Unselected = default;
    private readonly int[]? _indexes;
    public DrawingTreeDataGridIndexPath(int index)
    {
        if (index < 0)
            throw new ArgumentOutOfRangeException(nameof(index));
        _indexes = [index];
    }

    private DrawingTreeDataGridIndexPath(int[] indexes, int appendedIndex)
    {
        _indexes = new int[indexes.Length + 1];
        indexes.CopyTo(_indexes, 0);
        _indexes[indexes.Length] = appendedIndex;
    }

    public DrawingTreeDataGridIndexPath(params int[] indexes) : this((IEnumerable<int>)indexes)
    {
    }

    public DrawingTreeDataGridIndexPath(IEnumerable<int> indexes)
    {
        if (indexes is null)
            throw new ArgumentNullException(nameof(indexes));
        _indexes = indexes.ToArray();
        if (_indexes.Any(i => i < 0))
            throw new ArgumentOutOfRangeException(nameof(indexes));
    }

    public static DrawingTreeDataGridIndexPath Parse(string text)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));
        if (string.IsNullOrWhiteSpace(text) || text.Trim() == "-1")
            return default;
        return new(text.Split(',').Select(value => int.Parse(value.Trim(), System.Globalization.CultureInfo.InvariantCulture)));
    }

    public int Count => _indexes?.Length ?? 0;

    public int this[int index] => (_indexes ?? Array.Empty<int>())[index];
    public DrawingTreeDataGridIndexPath Append(int index)
    {
        if (index < 0)
            throw new ArgumentOutOfRangeException(nameof(index));
        return _indexes is { Length: > 0 } indexes ? new(indexes, index) : new(index);
    }

    public DrawingTreeDataGridIndexPath Slice(int start, int length) => new((_indexes ?? Array.Empty<int>()).Skip(Checked(start, length)).Take(length));
    private int Checked(int start, int length)
    {
        if (start < 0 || length < 0 || start > Count - length)
            throw new ArgumentOutOfRangeException(nameof(start));
        return start;
    }

    public int[] ToArray() => _indexes?.ToArray() ?? Array.Empty<int>();
    public bool IsAncestorOf(in DrawingTreeDataGridIndexPath other) => Count < other.Count && IsPrefix(other);
    public bool IsParentOf(in DrawingTreeDataGridIndexPath other) => Count + 1 == other.Count && IsPrefix(other);
    private bool IsPrefix(DrawingTreeDataGridIndexPath other)
    {
        for (var i = 0; i < Count; i++)
            if (this[i] != other[i])
                return false;
        return true;
    }

    public int CompareTo(DrawingTreeDataGridIndexPath other)
    {
        for (var i = 0; i < Math.Min(Count, other.Count); i++)
        {
            var result = this[i].CompareTo(other[i]);
            if (result != 0)
                return result;
        }

        return Count.CompareTo(other.Count);
    }

    public bool Equals(DrawingTreeDataGridIndexPath other) => Count == other.Count && IsPrefix(other);
    public override bool Equals(object? obj) => obj is DrawingTreeDataGridIndexPath other && Equals(other);
    public override int GetHashCode()
    {
        unchecked
        {
            var hash = 17;
            if (_indexes is { } indexes)
                foreach (var value in indexes)
                    hash = hash * 31 + value;
            return hash;
        }
    }

    public override string ToString() => string.Join(",", this);
    public IEnumerator<int> GetEnumerator() => ((IEnumerable<int>)(_indexes ?? Array.Empty<int>())).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public static implicit operator DrawingTreeDataGridIndexPath(int index) => index < 0 ? default : new(index);
    public static bool operator ==(DrawingTreeDataGridIndexPath left, DrawingTreeDataGridIndexPath right) => left.Equals(right);
    public static bool operator !=(DrawingTreeDataGridIndexPath left, DrawingTreeDataGridIndexPath right) => !left.Equals(right);
}

public readonly struct DrawingTreeDataGridCellIndex : IEquatable<DrawingTreeDataGridCellIndex>
{
    public DrawingTreeDataGridCellIndex(int columnIndex, DrawingTreeDataGridIndexPath rowIndex)
    {
        ColumnIndex = columnIndex;
        RowIndex = rowIndex;
    }

    public int ColumnIndex { get; init; }
    public DrawingTreeDataGridIndexPath RowIndex { get; init; }

    public static DrawingTreeDataGridCellIndex Parse(string text)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));
        var separator = text.IndexOf(':');
        if (separator < 0)
            throw new FormatException("Expected column:row,path.");
        return new(int.Parse(text.Substring(0, separator), System.Globalization.CultureInfo.InvariantCulture), DrawingTreeDataGridIndexPath.Parse(text.Substring(separator + 1)));
    }

    public void Deconstruct(out int columnIndex, out DrawingTreeDataGridIndexPath rowIndex)
    {
        columnIndex = ColumnIndex;
        rowIndex = RowIndex;
    }

    public bool Equals(DrawingTreeDataGridCellIndex other) => ColumnIndex == other.ColumnIndex && RowIndex == other.RowIndex;
    public override bool Equals(object? obj) => obj is DrawingTreeDataGridCellIndex other && Equals(other);
    public override int GetHashCode() => unchecked(ColumnIndex * 397 ^ RowIndex.GetHashCode());
    public override string ToString() => $"{ColumnIndex}:{RowIndex}";
    public static bool operator ==(DrawingTreeDataGridCellIndex left, DrawingTreeDataGridCellIndex right) => left.Equals(right);
    public static bool operator !=(DrawingTreeDataGridCellIndex left, DrawingTreeDataGridCellIndex right) => !left.Equals(right);
}

public interface IDrawingTreeDataGridRowModel
{
    object? Header { get; }

    GridLength Height { get; set; }

    object? Model { get; }

    int ModelIndex { get; }

    DrawingTreeDataGridIndexPath ModelIndexPath { get; }
}

public interface IDrawingTreeDataGridCellModel
{
    bool CanEdit { get; }

    DrawingTreeDataGridBeginEditGestures EditGestures { get; }

    object? Value { get; }

    HorizontalAlignment HorizontalContentAlignment { get; }

    VerticalAlignment VerticalContentAlignment { get; }
}

public interface IDrawingTreeDataGridExpander
{
    bool IsExpanded { get; set; }

    bool ShowExpander { get; }
}
