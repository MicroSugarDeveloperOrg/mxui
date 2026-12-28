using System.Collections;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless selection over borrowed data. Selection is independent of realized containers.</summary>
public interface IDrawingListBox : IDrawingTemplatedControl
{
    IEnumerable? ItemsSource { get; set; }
    IDrawingDataTemplate? ItemTemplate { get; set; }
    IDrawingItemsPanelTemplate? ItemsPanel { get; set; }
    SelectionMode SelectionMode { get; set; }
    int SelectedIndex { get; set; }
    object? SelectedItem { get; set; }
    IReadOnlyList<int> SelectedIndexes { get; }
    IReadOnlyList<object?> SelectedItems { get; }
    event EventHandler<SelectionChangedEventArgs>? SelectionChanged;
    void Select(int index, bool extend = false, bool toggle = false);
    void SelectAll();
    void ClearSelection();
    void RefreshItems();
    void ScrollIntoView(int index);
}

public interface IDrawingListBoxItem : IDrawingTemplatedControl
{
    object? Item { get; }
    int ItemIndex { get; }
    bool IsSelected { get; set; }
}
