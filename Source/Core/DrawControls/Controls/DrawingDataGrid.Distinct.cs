using System.Collections;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public enum DistinctSearchBehavior { KeepSelection, CheckMatches }
public enum DistinctValueScope { OtherColumns, BaseRows, CurrentResult }
public sealed record DistinctValueQuery(DrawingDataGridColumn Column,
    IReadOnlyList<DrawingDataGridColumnFilter> Filters, DistinctValueScope Scope,
    string Search, int PageSize, string? Cursor, long Revision);
public sealed record DistinctValue(object? Key, string Label, long? Count);
public sealed record DistinctValuePage(IReadOnlyList<DistinctValue> Values, string? NextCursor, long Revision);
public interface IDistinctValueSource
{
    Task<DistinctValuePage> ReadAsync(DistinctValueQuery query, CancellationToken cancellation);
}

public partial class DrawingDataGrid
{
    private static readonly BindablePropertyKey<DrawingDataGrid, int> VisibleRowCountKey =
        BindableProperty<DrawingDataGrid, int>.CreateReadOnly(nameof(VisibleRowCount), 0);
    public static readonly BindableProperty<DrawingDataGrid, int> VisibleRowCountProperty = VisibleRowCountKey.BindableProperty;
    public int VisibleRowCount => GetValue(VisibleRowCountProperty);

    public static readonly BindableProperty<DrawingDataGrid, IDrawingDataTemplate?> DistinctEditorTemplateProperty =
        BindableProperty<DrawingDataGrid, IDrawingDataTemplate?>.Create(nameof(DistinctEditorTemplate), null,
            propertyChanged: static (g, _, _) => g.CloseDistinctEditor());
    public IDrawingDataTemplate? DistinctEditorTemplate { get => GetValue(DistinctEditorTemplateProperty); set => SetValue(DistinctEditorTemplateProperty, value); }

    public static readonly BindableProperty<DrawingDataGrid, IDistinctValueSource?> DistinctValueSourceProperty =
        BindableProperty<DrawingDataGrid, IDistinctValueSource?>.Create(nameof(DistinctValueSource), null,
            propertyChanged: static (g, _, _) => { g.CloseDistinctEditor(); g._part?.Refresh(); });
    public IDistinctValueSource? DistinctValueSource { get => GetValue(DistinctValueSourceProperty); set => SetValue(DistinctValueSourceProperty, value); }

    public static readonly BindableProperty<DrawingDataGrid, DistinctSearchBehavior> DistinctSearchBehaviorProperty =
        BindableProperty<DrawingDataGrid, DistinctSearchBehavior>.Create(nameof(DistinctSearchBehavior), DistinctSearchBehavior.KeepSelection,
            validateValue: static (_, v) => v is DistinctSearchBehavior.KeepSelection or DistinctSearchBehavior.CheckMatches);
    public DistinctSearchBehavior DistinctSearchBehavior { get => GetValue(DistinctSearchBehaviorProperty); set => SetValue(DistinctSearchBehaviorProperty, value); }

    public static readonly BindableProperty<DrawingDataGrid, DistinctValueScope> DistinctScopeProperty =
        BindableProperty<DrawingDataGrid, DistinctValueScope>.Create(nameof(DistinctScope), DistinctValueScope.OtherColumns,
            validateValue: static (_, v) => v is >= DistinctValueScope.OtherColumns and <= DistinctValueScope.CurrentResult,
            propertyChanged: static (g, _, _) => g._distinct?.Refresh());
    public DistinctValueScope DistinctScope { get => GetValue(DistinctScopeProperty); set => SetValue(DistinctScopeProperty, value); }

    public static readonly BindableProperty<DrawingDataGrid, int> DistinctPageSizeProperty =
        BindableProperty<DrawingDataGrid, int>.Create(nameof(DistinctPageSize), 100,
            validateValue: static (_, v) => v is >= 1 and <= 500, propertyChanged: static (g, _, _) => g._distinct?.Refresh());
    public int DistinctPageSize { get => GetValue(DistinctPageSizeProperty); set => SetValue(DistinctPageSizeProperty, value); }

    public static readonly BindableProperty<DrawingDataGrid, bool> IsLiveFilteringProperty =
        BindableProperty<DrawingDataGrid, bool>.Create(nameof(IsLiveFiltering), false,
            propertyChanged: static (g, _, value) => g.SetLiveObservation(value && g.IsPresentationLoaded));
    public bool IsLiveFiltering { get => GetValue(IsLiveFilteringProperty); set => SetValue(IsLiveFilteringProperty, value); }

    private void SetLiveObservation(bool active)
    {
        _view?.SetLiveFiltering(active);
    }

    internal IMxuiDispatcher? FilterDispatcher => VisualRoot is DrawingScene scene
        ? scene.CompositionDispatcher ?? scene.Application?.Dispatcher : null;

    private void QueueLiveRefresh()
    {
        if (_view is not { PendingLiveRefresh: null } view || _committing || IsRowEditing || IsDisposed) return;
        // A projection change, unload or disabling live filtering retires this particular callback.
        var pending = new object();
        void Refresh()
        {
            if (_view != view || !ReferenceEquals(view.PendingLiveRefresh, pending)) return;
            view.PendingLiveRefresh = null;
            if (IsLiveFiltering && IsPresentationLoaded && !IsDisposed && !IsRowEditing && !_committing)
                RefreshItems();
        }
        view.PendingLiveRefresh = pending;
        if (MxuiDispatcherBase.CaptureBackgroundPost(FilterDispatcher) is { } post) post(Refresh);
        else Refresh();
    }

    private DrawingDataGridDistinctFilterSession? _distinct;
    internal bool CanRequestFilter => _pagedItems is null || DistinctValueSource is not null && _filterRequested is not null;
    internal IList DistinctRows => _view?.SourceRows ?? Array.Empty<object?>();
    internal void CloseDistinctEditor() => _distinct?.Close();
    internal DrawingDataGridDistinctFilterSession BeginDistinct(DrawingDataGridColumn column, Action close)
    {
        CloseDistinctEditor();
        return _distinct = new(this, column, close);
    }
    internal void EndDistinct(DrawingDataGridDistinctFilterSession session)
    {
        if (_distinct == session) _distinct = null;
    }

    private void PublishVisibleCount()
    {
        int count = _pagedItems is IConfirmedPageCount paged ? paged.ConfirmedCount : Rows.Count;
        if (count != VisibleRowCount) SetValue(VisibleRowCountKey, count);
    }
}
