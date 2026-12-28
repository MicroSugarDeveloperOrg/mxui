using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingTreeDataGrid
{
    internal bool EffectiveCanResize => GetValueSource(CanUserResizeColumnsProperty) == ValueSource.Default ? ActiveSource?.CanUserResizeColumns ?? false : CanUserResizeColumns;
    internal bool EffectiveCanReorder => GetValueSource(CanUserReorderColumnsProperty) == ValueSource.Default ? ActiveSource?.CanUserReorderColumns ?? false : CanUserReorderColumns;
    internal bool EffectiveCanSort => GetValueSource(CanUserSortColumnsProperty) == ValueSource.Default ? ActiveSource?.CanUserSortColumns ?? true : CanUserSortColumns;
    internal bool EffectiveTriState => GetValueSource(AllowTriStateSortingProperty) == ValueSource.Default ? ActiveSource?.AllowTriStateSorting ?? false : AllowTriStateSorting;
    internal bool EffectiveShowHeaders => GetValueSource(ShowColumnHeadersProperty) == ValueSource.Default ? ActiveSource?.ShowColumnHeaders ?? true : ShowColumnHeaders;
    internal bool EffectiveDragRows => GetValueSource(AutoDragDropRowsProperty) == ValueSource.Default ? ActiveSource?.AutoDragDropRows ?? false : AutoDragDropRows;
    private DrawingTreeDataGridSelectionMode EffectiveSelectionMode => GetValueSource(SelectionModeProperty) == ValueSource.Default && Source?.Selection is { } selection ? (selection.IsCellSelectionModel ? DrawingTreeDataGridSelectionMode.Cell : DrawingTreeDataGridSelectionMode.Row) | (selection.SingleSelect ? DrawingTreeDataGridSelectionMode.None : DrawingTreeDataGridSelectionMode.Multiple) : SelectionMode;

    protected override void OnEffectiveInputStateChanged()
    {
        if (!IsInputEnabled)
        {
            CancelEdit();
            CancelRowDrag();
        }

        base.OnEffectiveInputStateChanged();
        RefreshCommands();
    }
}
