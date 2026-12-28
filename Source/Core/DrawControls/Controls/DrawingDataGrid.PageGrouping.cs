using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDataGrid
{
    public static readonly BindableProperty<DrawingDataGrid, DrawingDataGridPageGrouping?> PageGroupingProperty =
        BindableProperty<DrawingDataGrid, DrawingDataGridPageGrouping?>.Create(nameof(PageGrouping), null,
            propertyChanged: static (grid, _, _) => grid.ChangePageGrouping());
    /// <summary>Provider metadata for the current paged query; local GroupBy remains independent.</summary>
    public DrawingDataGridPageGrouping? PageGrouping { get => GetValue(PageGroupingProperty); set => SetValue(PageGroupingProperty, value); }
    private IReadOnlyList<DrawingDataGridGroup> _pageGroups = Array.Empty<DrawingDataGridGroup>();
    private DrawingDataGridPageGrouping? _retiredPageGrouping;
    private bool HasCurrentPageGrouping => _pagedItems is not null && PageGrouping is { } grouping &&
        !ReferenceEquals(grouping, _retiredPageGrouping) && ReferenceEquals(grouping.Source, _pagedItems) &&
        grouping.TotalCount == _pagedItems.Count &&
        (grouping.QueryVersion is null || _pagedItems is IAsyncIndexedRanges ranges && grouping.QueryVersion == ranges.QueryVersion);
    private void RebuildPageGroups()
    {
        var previous = _pageGroups;
        _pageGroups = HasCurrentPageGrouping ? Build(PageGrouping!.Groups, previous, null, 0) : Array.Empty<DrawingDataGridGroup>();
        IReadOnlyList<DrawingDataGridGroup> Build(IReadOnlyList<DrawingDataGridPageGroup> declarations,
            IReadOnlyList<DrawingDataGridGroup> old, DrawingDataGridGroup? parent, int level)
        {
            var result = new List<DrawingDataGridGroup>(declarations.Count);
            foreach (var declaration in declarations)
            {
                var prior = old.FirstOrDefault(group => Equals(group.Key, declaration.Key) && group.Header == declaration.Header);
                var group = new DrawingDataGridGroup(declaration.Key, declaration.Header, level)
                { Parent = parent, StartRowIndex = declaration.StartRowIndex, RowCount = declaration.RowCount, IsExpanded = prior?.IsExpanded ?? true };
                group.Children = Build(declaration.Children, prior?.Children ?? Array.Empty<DrawingDataGridGroup>(), group, level + 1);
                result.Add(group);
            }
            return result.AsReadOnly();
        }
    }
    private void ChangePageGrouping()
    {
        if (IsDisposed) return;
        if (!ReferenceEquals(PageGrouping, _retiredPageGrouping)) _retiredPageGrouping = null;
        CancelEdit(); RebuildPageGroups(); ObserveGroups(); InvalidateRowLayout();
        RaisePropertyChanged(nameof(Groups));
    }
    protected override void OnItemsSourceNotification(System.Collections.Specialized.NotifyCollectionChangedEventArgs change)
    {
        // Even a provider without a query-version facet cannot reuse old metadata after Reset.
        if (_pagedItems is not null) _retiredPageGrouping = PageGrouping;
        base.OnItemsSourceNotification(change);
    }
}
