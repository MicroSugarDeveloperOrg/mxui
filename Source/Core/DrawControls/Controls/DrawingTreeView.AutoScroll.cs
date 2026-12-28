using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard SelectingItemsControl.AutoScrollToSelectedItem for TreeView: a selected item set in code is scrolled into
// view when its row is visible (expanded ancestors). Keyboard navigation already scrolls its current row.
public partial class DrawingTreeView
{
    public static readonly BindableProperty<DrawingTreeView, bool> AutoScrollToSelectedItemProperty =
        BindableProperty<DrawingTreeView, bool>.Create(nameof(AutoScrollToSelectedItem), true);
    /// <summary>Scroll the selected item's row into view when the selection changes (default true).</summary>
    public bool AutoScrollToSelectedItem { get => GetValue(AutoScrollToSelectedItemProperty); set => SetValue(AutoScrollToSelectedItemProperty, value); }

    internal void ScrollSelectedItemIntoView()
    {
        if (!AutoScrollToSelectedItem || SelectedItem is not { } selected || _presenter is null) return;
        var index = _rows.FindIndex(row => ReferenceEquals(row.Item, selected));
        if (index >= 0) _presenter.ScrollIntoView(index);
    }
}
