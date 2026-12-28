namespace MicroSugar.Mxui.DrawControls;

public static partial class DrawingTree
{
    /// <summary>Structural visual root, including a tree not yet Loaded. Unlike GetVisualRoot, this is not a mount-state query.</summary>
    public static IDrawingRoot? GetVisualTreeRoot(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        IDrawingElement? current = element, fast = element;
        while (current is not null)
        {
            if (current is IDrawingRoot root) return root;
            current = current.VisualParent; fast = fast?.VisualParent?.VisualParent;
            if (current is not null && ReferenceEquals(current, fast)) return null;
        }
        return null;
    }
}
