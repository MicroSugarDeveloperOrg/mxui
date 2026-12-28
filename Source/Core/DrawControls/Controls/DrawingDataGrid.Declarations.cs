using System.Collections.Specialized;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Observable MVVM inputs. Applied in layout order after generated MXAML has built columns/bindings.</summary>
public partial class DrawingDataGrid
{
    public static readonly BindableProperty<DrawingDataGrid, IEnumerable<DrawingDataGridMerge>?> MergedCellsSourceProperty =
        BindableProperty<DrawingDataGrid, IEnumerable<DrawingDataGridMerge>?>.Create(nameof(MergedCellsSource), null,
            propertyChanged: static (grid, _, _) => grid.ChangeMergeDeclarations());
    public static readonly BindableProperty<DrawingDataGrid, IEnumerable<DrawingDataGridGroupDescription>?> GroupDescriptionsSourceProperty =
        BindableProperty<DrawingDataGrid, IEnumerable<DrawingDataGridGroupDescription>?>.Create(nameof(GroupDescriptionsSource), null,
            propertyChanged: static (grid, _, _) => grid.ChangeGroupDeclarations());
    public static readonly BindableProperty<DrawingDataGrid, IEnumerable<int>?> ExpandedRowDetailsSourceProperty =
        BindableProperty<DrawingDataGrid, IEnumerable<int>?>.Create(nameof(ExpandedRowDetailsSource), null,
            propertyChanged: static (grid, _, _) => grid.ChangeDetailsDeclarations(), defaultBindingMode: BindingMode.TwoWay);
    /// <summary>One-way positional merge declarations for the current data view. Collection changes replace the effective set atomically.</summary>
    public IEnumerable<DrawingDataGridMerge>? MergedCellsSource { get => GetValue(MergedCellsSourceProperty); set => SetValue(MergedCellsSourceProperty, value); }
    /// <summary>Local grouping declarations. Paged sources use provider-owned <see cref="PageGrouping"/> instead.</summary>
    public IEnumerable<DrawingDataGridGroupDescription>? GroupDescriptionsSource { get => GetValue(GroupDescriptionsSourceProperty); set => SetValue(GroupDescriptionsSourceProperty, value); }
    /// <summary>Expanded view-row indices. User changes publish a replacement snapshot, without mutating the supplied collection.</summary>
    public IEnumerable<int>? ExpandedRowDetailsSource { get => GetValue(ExpandedRowDetailsSourceProperty); set => SetValue(ExpandedRowDetailsSourceProperty, value); }
    private IDisposable? _mergeDeclarationsLease, _groupDeclarationsLease, _detailsDeclarationsLease;
    private bool _mergeDeclarationsPending, _groupDeclarationsPending, _detailsDeclarationsPending, _applyingDeclarations, _publishingDetails, _detailsStateRetired;
    private void ChangeMergeDeclarations()
    {
        _mergeDeclarationsLease?.Dispose(); _mergeDeclarationsLease = null;
        if (MergedCellsSource is INotifyCollectionChanged source)
            _mergeDeclarationsLease = new DrawingWeakCollectionSubscription<DrawingDataGrid>(source, this, static (grid, sender, _) =>
            { if (ReferenceEquals(sender, grid.MergedCellsSource)) grid.InvalidateMergeDeclarations(); });
        InvalidateMergeDeclarations();
    }
    private void InvalidateMergeDeclarations() { _mergeDeclarationsPending = true; InvalidateMeasure(); }
    private void ChangeGroupDeclarations()
    {
        _groupDeclarationsLease?.Dispose(); _groupDeclarationsLease = null;
        if (GroupDescriptionsSource is INotifyCollectionChanged source)
            _groupDeclarationsLease = new DrawingWeakCollectionSubscription<DrawingDataGrid>(source, this, static (grid, sender, _) =>
            { if (ReferenceEquals(sender, grid.GroupDescriptionsSource)) grid.InvalidateGroupDeclarations(); });
        InvalidateGroupDeclarations();
    }
    private void InvalidateGroupDeclarations() { _groupDeclarationsPending = true; InvalidateMeasure(); }
    private void ChangeDetailsDeclarations()
    {
        _detailsDeclarationsLease?.Dispose(); _detailsDeclarationsLease = null;
        if (ExpandedRowDetailsSource is INotifyCollectionChanged source)
            _detailsDeclarationsLease = new DrawingWeakCollectionSubscription<DrawingDataGrid>(source, this, static (grid, sender, _) =>
            { if (ReferenceEquals(sender, grid.ExpandedRowDetailsSource)) grid.InvalidateDetailsDeclarations(); });
        if (!_publishingDetails) InvalidateDetailsDeclarations();
    }
    private void InvalidateDetailsDeclarations() { _detailsDeclarationsPending = true; InvalidateMeasure(); }
    private void PublishDetailsDeclarations()
    {
        if (_applyingDeclarations || _publishingDetails || _detailsDeclarationsPending) return;
        _publishingDetails = true;
        try { ExpandedRowDetailsSource = Array.AsReadOnly(_expandedDetails.OrderBy(row => row).ToArray()); }
        finally { _publishingDetails = false; }
    }
    protected override Size MeasureOverride(Size constraint)
    {
        ApplyGridDeclarations();
        if (_detailsStateRetired && !_detailsDeclarationsPending)
        {
            _detailsStateRetired = false;
            PublishDetailsDeclarations();
        }
        return base.MeasureOverride(constraint);
    }
    private void ApplyGridDeclarations()
    {
        if (_applyingDeclarations || IsDisposed) return;
        _applyingDeclarations = true;
        try
        {
            if (_groupDeclarationsPending)
            {
                var groups = GroupDescriptionsSource?.Take(17).ToArray() ?? Array.Empty<DrawingDataGridGroupDescription>();
                _groupDeclarationsPending = false;
                GroupBy(groups);
            }
            // Empty source/column definitions may still be waiting for their binding inputs.
            if (Rows.Count == 0 || Columns.Count == 0) return;
            if (_detailsDeclarationsPending)
            {
                var rows = ExpandedRowDetailsSource?.Take(100001).ToArray() ?? Array.Empty<int>();
                if (rows.Length > 100000 || rows.Any(row => row < 0 || row >= Rows.Count)) throw new ArgumentException("Row detail declarations exceed the current view or budget.");
                _detailsDeclarationsPending = false;
                var wanted = new HashSet<int>(rows);
                using var update = BeginRowLayoutUpdate();
                foreach (var row in _expandedDetails.Where(row => !wanted.Contains(row)).ToArray()) SetRowDetailsExpanded(row, false);
                foreach (var row in wanted) SetRowDetailsExpanded(row, true);
                _detailsStateRetired = false;
            }
            if (_mergeDeclarationsPending)
            {
                var regions = MergedCellsSource?.Take(4097).ToArray() ?? Array.Empty<DrawingDataGridMerge>();
                _mergeDeclarationsPending = false;
                SetMergedCells(regions);
            }
            ApplyCellSelectionDeclarations();
        }
        finally { _applyingDeclarations = false; }
    }
}
