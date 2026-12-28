using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Two-axis template viewport. Local DIP hit geometry is presented, not queued.
/// Data, selection, column qualifications and edit transactions belong to the owner.</summary>
public interface IDrawingDataGridPresenter : IDrawingElement
{
    IDisposable Attach(IDrawingDataGridPresentationContext context);
    /// <summary>Stable capability for this attachment. False requires a read-only owner.</summary>
    bool SupportsEditing { get; }
    int RealizedRowCount { get; }
    int RealizedCellCount { get; }
    double BodyHeight { get; }
    double HorizontalOffset { get; }
    double VerticalOffset { get; }
    double ScrollingViewportWidth { get; }
    double ScrollingExtentWidth { get; }
    void Refresh(bool force = true);
    void InvalidateColumns();
    void MarkColumnsDirty();
    void SynchronizeSelection();
    void RefreshForeground();
    void RefreshAlignment();
    void RefreshPage(int start, int count);
    void ScrollIntoView(int row, int column);
    void ScrollTo(double horizontalOffset, double verticalOffset);
    void ScrollFromBar(double horizontalOffset, double verticalOffset, bool deferVisual);
    void FlushPendingScroll();
    void SetSelectionDrag(Point position);
    void EndSelectionDrag();
    void CancelColumnDrop();
    IDrawingDataGridCellPresentation? FindPresentedCell(int row, int column);
    IDrawingDataGridCellPresentation? HitCell(Point position);
}

/// <summary>Borrowed live occurrence, independent of concrete Cell/Row types.</summary>
public interface IDrawingDataGridCellPresentation : IDrawingElement, IDrawingSemanticTableCellElement
{
    int RowIndex { get; }
    int ColumnIndex { get; }
    DrawingDataGridColumn? Column { get; }
    DrawingDataGridCellIdentity? PresentationIdentity { get; }
    object? ValidationSource { get; }
    string? ValidationProperty { get; }
    void PresentValidation(object source, string? error);
}

/// <summary>Hosts borrow the owner-created editor: detach, never dispose it.
/// Before recycling call context.RetireCell. The owner disposes its generated
/// visual while attached, then calls HideEditor; removal must accept a disposed visual.</summary>
public interface IDrawingDataGridCellEditHost : IDrawingDataGridCellPresentation
{
    void ShowEditor(IDrawingElement visual);
    void HideEditor();
}

/// <summary>Owner-issued canonical occurrence; a copied record is not a valid request token.</summary>
public sealed record DrawingDataGridCellIdentity(object Identity, long Revision, int RowIndex,
    int ColumnIndex, object? Item, DrawingDataGridColumn Column);
public readonly record struct DrawingDataGridLayoutEntry(int RowIndex, DrawingDataGridGroup? Group,
    double Top, double CellHeight, double DetailsHeight);

public interface IDrawingDataGridPresentationContext
{
    bool IsActive { get; }
    long Revision { get; }
    IDrawingElement Scope { get; }
    IDrawingSemanticTableElement? Table { get; }
    int RowCount { get; }
    IReadOnlyList<DrawingDataGridColumn> Columns { get; }
    IReadOnlyList<DrawingDataGridGroup> Groups { get; }
    IReadOnlyList<DrawingDataGridSortDescription> SortDescriptions { get; }
    int LayoutVersion { get; }
    int LayoutEntryCount { get; }
    double RowExtent { get; }
    double RowHeight { get; }
    double HeaderHeight { get; }
    int FrozenColumnCount { get; }
    bool IsReadOnly { get; }
    bool AutoRowHeight { get; }
    bool CanResizeColumns { get; }
    bool CanReorderColumns { get; }
    Brush? Foreground { get; }
    HorizontalAlignment HorizontalContentAlignment { get; }
    VerticalAlignment VerticalContentAlignment { get; }
    IDrawingDataTemplate? RowDetailsTemplate { get; }
    object? GetItem(int row);
    DrawingDataGridCellIdentity GetCellIdentity(int row, int column);
    bool IsCurrent(DrawingDataGridCellIdentity identity);
    bool IsSelected(int row, int column);
    bool IsCurrentCell(int row, int column);
    DrawingDataGridLayoutEntry GetLayoutEntry(int index);
    DrawingDataGridLayoutEntry GetRowLayout(int row);
    int FindLayoutEntry(double offset);
    void RequestRange(int start, int count);
    void ReportMeasuredHeight(DrawingDataGridCellIdentity identity, double height);
    bool Select(DrawingDataGridCellIdentity identity, bool extend = false, bool toggle = false);
    bool SelectSemantic(DrawingDataGridCellIdentity identity, bool selected, bool add = false);
    bool SetSemanticValue(DrawingDataGridCellIdentity identity, string value);
    bool BeginEdit(DrawingDataGridCellIdentity identity);
    bool CommitEdit();
    void RetireCell(IDrawingDataGridCellPresentation cell);
    bool Sort(DrawingDataGridCellIdentity identity, bool append = false);
    bool ReorderColumn(DrawingDataGridCellIdentity identity, int newIndex);
    bool ResizeColumn(DrawingDataGridCellIdentity identity, double width);
    bool SetGroupExpanded(DrawingDataGridGroup group, bool expanded);
    bool HandleKey(KeyEventArgs key);
    void PublishScrollMetrics();
    void OwnGeneratedElement(IDrawingElement element);
}
