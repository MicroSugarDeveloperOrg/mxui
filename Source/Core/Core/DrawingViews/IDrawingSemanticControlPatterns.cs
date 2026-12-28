namespace MicroSugar.Mxui.DrawControls;

/// <summary>A scalar display value, independent of the accessible name and editor text.
/// Select-only controls report a read-only value; selection remains an item operation.</summary>
public readonly record struct DrawingSemanticValueState(string Value, bool IsReadOnly);
public interface IDrawingSemanticValueElement : IDrawingSemanticElement
{
    DrawingSemanticValueState SemanticValueState { get; }
    bool SetSemanticValue(string value);
}

/// <summary>Native range protocols use finite double values. Absence and indeterminate
/// progress are explicit; neither is an invented zero value.</summary>
public readonly record struct DrawingSemanticRangeState(double Minimum, double Maximum, double Value,
    double SmallChange, double LargeChange, bool IsReadOnly, bool HasValue = true, bool IsIndeterminate = false);

public interface IDrawingSemanticRangeElement : IDrawingSemanticElement
{
    DrawingSemanticRangeState SemanticRangeState { get; }
    bool SetSemanticRangeValue(double value);
}

public enum DrawingSemanticExpansionState { Leaf, Collapsed, Expanded }
public interface IDrawingSemanticExpandCollapseElement : IDrawingSemanticElement
{
    DrawingSemanticExpansionState SemanticExpansionState { get; }
    bool SetSemanticExpanded(bool expanded);
}

/// <summary>Indices refer to the current logical source (the visible flattened source
/// for a tree). Querying one item realizes at most its viewport, never the whole source.</summary>
public interface IDrawingSemanticSelectionElement : IDrawingSemanticElement
{
    int SemanticItemCount { get; }
    bool SemanticCanSelectMultiple { get; }
    bool SemanticIsSelectionRequired { get; }
    IReadOnlyList<int> SemanticSelectedIndexes { get; }
    /// <summary>The keyboard cursor in the current source, independent of multiple selection.</summary>
    int SemanticFocusedIndex { get; }
    IDrawingSemanticSelectionItemElement? GetSemanticItem(int index);
}
public interface IDrawingSemanticSelectionItemElement : IDrawingSemanticElement
{
    IDrawingSemanticSelectionElement? SemanticSelectionOwner { get; }
    int SemanticItemIndex { get; }
    bool SemanticIsSelected { get; }
    bool SelectSemantic(bool selected, bool addToSelection = false);
}

/// <summary>A composite that supplies its own logical item semantics can hide the
/// duplicate generic selector semantics inside its template, without selector knowledge of its type.</summary>
public interface IDrawingSemanticTemplateItemsOwner
{
    bool HidesTemplateItemSemantics { get; }
}

/// <summary>One-based tree level and sibling position; ParentIndex is in the owner's flattened source.</summary>
public readonly record struct DrawingSemanticHierarchyState(int Level, int PositionInSet, int SetSize, int ParentIndex = -1);
public interface IDrawingSemanticHierarchyElement : IDrawingSemanticSelectionItemElement
{
    DrawingSemanticHierarchyState SemanticHierarchyState { get; }
}
