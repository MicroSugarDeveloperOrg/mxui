using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>One ordered sort key. Sorting is explicit, stable and independent of realization.</summary>
public sealed class DrawingDataGridSortDescription
{
    public DrawingDataGridColumn Column { get; }
    public ListSortDirection Direction { get; }
    public DrawingDataGridSortDescription(DrawingDataGridColumn column, ListSortDirection direction = ListSortDirection.Ascending)
    {
        Column = column ?? throw new ArgumentNullException(nameof(column));
        if (direction is not (ListSortDirection.Ascending or ListSortDirection.Descending)) throw new ArgumentOutOfRangeException(nameof(direction));
        Direction = direction;
    }
}
