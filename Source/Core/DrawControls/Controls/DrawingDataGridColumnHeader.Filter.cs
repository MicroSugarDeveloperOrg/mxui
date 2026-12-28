using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>PART_FilterButton opens a themed <see cref="DrawingDataGridColumnFilterEditor"/> in a flyout owned by the header.</summary>
public partial class DrawingDataGridColumnHeader
{
    private DrawingFlyout? _filterPopup;
    private DrawingDataGridDistinctFilterSession? _session;
    private IDrawingElement? _distinctContent;
    private DrawingDataGridColumnFilterEditor? _filterEditor;

    /// <summary>The open filter editor, or null.</summary>
    public DrawingDataGridColumnFilterEditor? FilterEditor => _filterEditor;

    /// <summary>Opens the column filter editor, or closes it when open. A grid handler of the filter request may
    /// replace the editor (RequestColumnFilter returns true).</summary>
    public void ToggleFilterEditor()
    {
        if (_filterPopup is not null) { RetireFilterEditor(); return; }
        if (!CanFilter || !IsInputEnabled || _owner is not { IsDisposed: false } grid || _column is not { Binding: { } binding } column) return;
        if (grid.RequestColumnFilter(column) || !CanFilter || grid.IsDisposed || column.Binding != binding) return;
        // Paged providers must own the whole query through ColumnFilterRequested.
        if (grid.ItemsSource is IAsyncIndexedItems) return;
        if (grid.DistinctEditorTemplate is { } template)
        {
            var session = _session = grid.BeginDistinct(column, RetireFilterEditor);
            try
            {
                _distinctContent = template.Create(session);
                _distinctContent.DataContext = session;
                if (ShowEditor(_distinctContent) && _session == session) session.Refresh();
            }
            catch { RetireFilterEditor(); throw; }
            return;
        }
        var editor = _filterEditor = new DrawingDataGridColumnFilterEditor(); editor.Edit(grid, column, binding);
        editor.Completed += FilterEditorCompleted;
        if (ShowEditor(editor)) editor.FocusInput();
    }

    private bool ShowEditor(IDrawingElement content)
    {
        var popup = _filterPopup = new DrawingFlyout { Content = content, IsLightDismissEnabled = true };
        LogicalOnlyChildren.Add(popup); popup.Closed += FilterPopupClosed;
        PropertyChanged += FilterHeaderChanged;
        if (popup.ShowAt((IDrawingElement?)_filterButton ?? this)) return true;
        RetireFilterEditor();
        return false;
    }

    private void FilterButtonClicked(object? sender, EventArgs e) => ToggleFilterEditor();
    private void FilterEditorCompleted(object? sender, EventArgs e) => RetireFilterEditor();
    private void FilterPopupClosed(object? sender, EventArgs e) => RetireFilterEditor();
    private void FilterHeaderChanged(object? sender, PropertyChangedEventArgs args)
    { if (args.PropertyName is nameof(Column) or nameof(OwnerGrid) || !CanFilter) RetireFilterEditor(); }

    /// <summary>Closes the editor and disposes the flyout and the editor (its template inputs retire with it).</summary>
    internal void RetireFilterEditor()
    {
        var popup = _filterPopup; var editor = _filterEditor;
        _filterPopup = null; _filterEditor = null;
        var session = _session; _session = null;
        var content = _distinctContent; _distinctContent = null;
        session?.End();
        if (popup is null && editor is null && content is null) return;
        PropertyChanged -= FilterHeaderChanged;
        if (editor is not null) editor.Completed -= FilterEditorCompleted;
        try
        {
            if (popup is not null)
            { popup.Closed -= FilterPopupClosed; popup.Close(); popup.Content = null; LogicalOnlyChildren.Remove(popup); popup.Dispose(); }
        }
        finally
        {
            if (editor is { IsDisposed: false }) editor.Dispose();
            if (content is { IsDisposed: false }) { content.DataContext = null; content.Dispose(); }
        }
    }
}
