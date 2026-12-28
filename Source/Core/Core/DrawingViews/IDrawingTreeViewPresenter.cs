using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional generic hit capability. Coordinates/bounds use viewport-local DIP and
/// committed visible geometry, never estimated offsets or ItemExtent.</summary>
public interface IDrawingItemsViewport : IDrawingElement
{
    long PresentationRevision { get; }
    bool TryHitItem(Point position, out DrawingItemsViewportHit hit);
}
public readonly record struct DrawingItemsViewportHit(int Index, Rect Bounds, long Revision);

/// <summary>Tree presentation session. Hierarchy, logical selection and lazy I/O belong to the owner.</summary>
public interface IDrawingTreeViewPresenter : IDrawingElement
{
    IDisposable Attach(IDrawingTreeViewPresentationContext context);
    void Synchronize();
    void SynchronizeSelection();
    void ScrollIntoView(int visibleIndex);
    IDrawingSemanticSelectionItemElement? GetSemanticItem(int visibleIndex);
    /// <summary>Null disables pointer reordering only.</summary>
    IDrawingItemsViewport? ItemsViewport { get; }
}

/// <summary>Borrowed immutable row occurrence; opaque Identity identifies a path, not just Item.
/// A row is actionable only while its context and revision are current.</summary>
public sealed record DrawingTreeRow(object Identity, long Revision, int Index, object? Item,
    int Depth, bool HasChildren, object? Header, IDrawingDataTemplate? HeaderTemplate,
    object? ParentIdentity = null, int ParentIndex = -1, int PositionInSet = 0, int SetSize = 0);

/// <summary>Optional input membership for an independent generated tree row.
/// Nested independent inputs are not treated as row-selection gestures.</summary>
public interface IDrawingTreeRowElement : IDrawingElement
{
    DrawingTreeRow? Row { get; }
}

public interface IDrawingTreeViewPresentationContext
{
    bool IsActive { get; }
    long Revision { get; }
    IReadOnlyList<DrawingTreeRow> Rows { get; }
    IReadOnlyList<int> SelectedVisibleIndexes { get; }
    IDrawingElement Scope { get; }
    IDrawingSemanticSelectionElement? SelectionOwner { get; }
    SelectionMode SelectionMode { get; }
    double ItemExtent { get; }
    double Height { get; }
    bool IsReorderEnabled { get; }
    event EventHandler? Changed;
    bool IsCurrent(DrawingTreeRow row);
    bool IsSelected(DrawingTreeRow row);
    bool IsExpanded(DrawingTreeRow row);
    bool IsEnabled(DrawingTreeRow row);
    bool Select(DrawingTreeRow row, bool extend = false, bool toggle = false);
    /// <summary>Adopts visible selection while preserving owner-managed collapsed selection.</summary>
    bool SetVisibleSelection(IReadOnlyList<int> indexes, int primaryIndex);
    bool SetExpanded(DrawingTreeRow row, bool expanded);
    bool HandleKey(KeyEventArgs key);
    int GetSemanticIndex(DrawingTreeRow row);
    DrawingSemanticHierarchyState GetHierarchy(DrawingTreeRow row);
    bool SelectSemantic(DrawingTreeRow row, bool selected, bool addToSelection);
    bool Drop(DrawingTreeRow row, DrawingRoutedPointerEventArgs args);
    void OwnGeneratedElement(IDrawingElement element);
}
