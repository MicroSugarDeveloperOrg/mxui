using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Live semantic projection of a visual drawing tree. Non-semantic containers are transparent.</summary>
public static class DrawingSemanticTree
{
    public static IReadOnlyList<IDrawingSemanticElement> GetChildren(IDrawingElement parent)
    {
        if (parent is null) throw new ArgumentNullException(nameof(parent));
        var result = new List<IDrawingSemanticElement>();
        if (parent.IsDisposed || !parent.IsVisible || parent is IDrawingPopupPresentation { IsOpen: false }) return result;
        var scope = GetActiveScope(parent);
        if (scope?.IsInSemanticScope(parent) == false) return result;
        Append(parent, result, scope);
        return result;
    }

    /// <summary>Whether a semantic element appears in the tree: not hidden, and not AccessibilityView.Raw (its children
    /// take its place either way).</summary>
    public static bool IsSemanticallyVisible(IDrawingElement element)
        => (element is not IDrawingSemanticVisibility visibility || visibility.IsSemanticVisible) &&
           element is not IDrawingSemanticAutomation { AccessibilityView: AccessibilityView.Raw };

    /// <summary>The nearest active scope containing this visual subtree, if any.</summary>
    public static IDrawingSemanticScope? GetActiveScope(IDrawingElement element)
    {
        for (var current = element; current is not null; current = current.VisualParent)
            if (current is IDrawingSemanticScope { IsSemanticScopeActive: true } scope) return scope;
        return null;
    }

    private static void Append(IDrawingElement parent, List<IDrawingSemanticElement> result, IDrawingSemanticScope? scope)
    {
        if (parent is IDrawingSemanticTraversalBoundary { HasSemanticDescendants: false } || parent is not IDrawingContainer container) return;
        foreach (var child in DrawingChildSnapshots.Get(container.Children))
        {
            if (child.IsDisposed || !ReferenceEquals(child.VisualParent, parent) || !child.IsVisible ||
                child is IDrawingPopupPresentation { IsOpen: false } || scope?.IsInSemanticScope(child) == false) continue;
            if (child is IDrawingSemanticElement semantic &&
                IsSemanticallyVisible(child))
                result.Add(semantic);
            else Append(child, result, scope);
        }
    }

    public static bool Contains(IDrawingElement root, IDrawingElement element)
    {
        if (root.IsDisposed || element.IsDisposed) return false;
        if (GetActiveScope(root)?.IsInSemanticScope(element) == false) return false;
        if (!IsSemanticallyVisible(element)) return false;
        for (IDrawingElement? current = element; current != null; current = current.VisualParent)
        {
            if (!current.IsVisible || current is IDrawingPopupPresentation { IsOpen: false } ||
                !ReferenceEquals(current, element) && current is IDrawingSemanticTraversalBoundary { HasSemanticDescendants: false }) return false;
            if (ReferenceEquals(current, root)) return true;
        }
        return false;
    }

    /// <summary>Visible accessibility bounds in root logical coordinates.</summary>
    public static Rect? GetBounds(IDrawingElement root, IDrawingElement element)
        => Contains(root, element) ? DrawingVisualGeometry.GetBounds(root, element) : null;
    public static Rect? GetBounds(IDrawingElement root, IDrawingElement element, Rect localRect)
        => Contains(root, element) ? DrawingVisualGeometry.GetBounds(root, element, localRect) : null;
    public static bool ContainsPoint(IDrawingElement root, IDrawingElement element, Point point)
        => Contains(root, element) && DrawingVisualGeometry.ContainsPoint(root, element, point);
    public static Point? ToLocal(IDrawingElement root, IDrawingElement element, Point point)
        => Contains(root, element) ? DrawingVisualGeometry.ToLocal(root, element, point) : null;
}
