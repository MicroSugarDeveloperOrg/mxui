using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Self-drawn IView; not an IVirtualView and has no native handler.</summary>
public interface IDrawingElement : IView, IPointerTarget, IDisposable
{
    /// <summary>Binding context inherited through logical ancestry; a local null blocks inheritance.</summary>
    object? DataContext { get; set; }
    /// <summary>Resources owned by this element. Ancestor lookup follows logical then templated ancestry.</summary>
    DrawingResourceDictionary Resources { get; }
    bool TryFindResource(object key, out object? value);
    bool TryFindResource(object key, object? theme, out object? value);
    /// <summary>Parent used by layout, rendering, clipping, hit testing and coordinate conversion.</summary>
    IDrawingElement? VisualParent { get; }
    /// <summary>Parent used by property inheritance, resources, styles and logical ownership.</summary>
    IDrawingElement? LogicalParent { get; }
    /// <summary>Control whose template produced this element; null for user-created tree nodes.</summary>
    IDrawingElement? TemplatedParent { get; }
    /// <summary>All logical children, including ordinary visual/logical children and logical-only content.</summary>
    IReadOnlyList<IDrawingElement> LogicalChildren { get; }
    bool IsVisible { get; set; }
    bool IsHitTestVisible { get; set; }
    bool IsInputEnabled { get; }
    bool IsDisposed { get; }
    event EventHandler? Invalidated;
    event EventHandler? FocusRequested;
    event EventHandler? Disposed;
    event EventHandler<DrawingParentChangedEventArgs>? VisualParentChanged;
    event EventHandler<DrawingParentChangedEventArgs>? LogicalParentChanged;
    event EventHandler<DrawingParentChangedEventArgs>? TemplatedParentChanged;
    event EventHandler? AncestryChanged;
    void Draw(IDrawingContext context);
    /// <summary>Request repaint and raise Invalidated. No native mapping.</summary>
    void InvalidateVisual();
    /// <summary>Finish pending layout; containers also update their children.</summary>
    void UpdateLayout();
    /// <summary>Release generation-scoped resources, including children for a container. Must be repeatable.</summary>
    void ReleaseDrawingResources();
    /// <summary>Tree callback after ancestry changed; containers propagate to descendants.</summary>
    void OnAncestryChanged();
    /// <summary>Raise the committed visual-parent transition.</summary>
    void OnVisualParentChanged(DrawingParentChangedEventArgs e);
    /// <summary>Raise the committed logical-parent transition.</summary>
    void OnLogicalParentChanged(DrawingParentChangedEventArgs e);
    /// <summary>Raise the committed templated-parent transition.</summary>
    void OnTemplatedParentChanged(DrawingParentChangedEventArgs e);
    /// <summary>Bubble a descendant's focus request, preserving the requesting element as event sender.</summary>
    void OnFocusRequested(IDrawingElement source);
}
