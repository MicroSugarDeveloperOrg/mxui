using System.Collections;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Static factory and child accessor; neither requires runtime reflection.</summary>
public interface IDrawingTreeDataTemplate : IDrawingDataTemplate
{
    IEnumerable? GetChildren(object? item);
}
public interface IDrawingTreeView : IDrawingTemplatedControl
{
    IEnumerable? ItemsSource { get; set; }
    IDrawingDataTemplate? ItemTemplate { get; set; }
    object? SelectedItem { get; set; }
    event EventHandler? SelectionChanged;
    bool GetIsExpanded(object item);
    void SetIsExpanded(object item, bool expanded);
    void RefreshItems();
}
public interface IDrawingTreeViewItem : IDrawingExpander
{
    IDrawingElementCollection Items { get; }
}
