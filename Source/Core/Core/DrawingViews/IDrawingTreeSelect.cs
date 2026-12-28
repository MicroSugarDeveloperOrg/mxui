using System.Collections;

namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingTreeSelect : IDrawingTemplatedControl
{
    IEnumerable? ItemsSource { get; set; }
    IDrawingTreeDataTemplate? ItemTemplate { get; set; }
    object? SelectedItem { get; set; }
    IReadOnlyList<object?> SelectedPath { get; }
    string SearchText { get; set; }
    bool IsDropDownOpen { get; set; }
    bool IsLeafSelectionOnly { get; set; }
    bool SelectItem(object? item);
    event EventHandler? SelectionChanged;
}
public sealed class DrawingTreeExpansionEventArgs(object item) : EventArgs
{ public object Item { get; } = item; }
