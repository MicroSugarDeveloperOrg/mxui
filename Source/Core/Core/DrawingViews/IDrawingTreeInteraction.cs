namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional multi-selection and mutable-hierarchy capabilities, independent of the template.</summary>
public interface IDrawingTreeInteraction
{
    SelectionMode SelectionMode { get; set; }
    bool IsReorderEnabled { get; set; }
    IReadOnlyList<object?> SelectedItems { get; }
    bool IsItemSelected(object? item);
    void SelectItem(object? item, bool extend = false, bool toggle = false);
    bool TryMoveItem(object item, object? newParent, int index);
}

public sealed class DrawingTreeMoveEventArgs(object item, object? oldParent, object? newParent, int index) : EventArgs
{
    public object Item { get; } = item;
    public object? OldParent { get; } = oldParent;
    public object? NewParent { get; } = newParent;
    public int Index { get; } = index;
    public bool Cancel { get; set; }
}
