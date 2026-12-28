namespace MicroSugar.Mxui.DrawControls;

/// <summary>A logical occurrence, independent of a recycled visual. Querying it must not
/// scroll, instantiate a template, or initiate asynchronous child loading.</summary>
public readonly record struct DrawingSemanticVirtualItem(string Name, bool IsEnabled, bool IsSelected,
    DrawingSemanticRole Role = DrawingSemanticRole.ListItem,
    DrawingSemanticHierarchyState? Hierarchy = null, DrawingSemanticExpansionState? Expansion = null);

/// <summary>Optional indexed logical accessibility source. Version changes retire all
/// occurrence IDs after source/hierarchy mutations, but not scrolling or selection.</summary>
public interface IDrawingSemanticVirtualSelection : IDrawingSemanticSelectionElement
{
    long SemanticItemsVersion { get; }
    bool TryGetSemanticVirtualItem(int index, out DrawingSemanticVirtualItem item);
    bool SelectSemanticVirtualItem(int index, bool selected, bool addToSelection);
    bool RealizeSemanticVirtualItem(int index);
    bool ExpandSemanticVirtualItem(int index, bool expanded);
    bool SetSemanticSelectionAll(bool selected);
}

/// <summary>A small committed-selection projection with no visual item containers.
/// Selected occurrences are published in snapshots for platforms without on-demand peers.
/// This is not the popup's candidate collection; queries must not load that collection.</summary>
public interface IDrawingSemanticSelectionProjection : IDrawingSemanticVirtualSelection { }

/// <summary>Optional actions for indexed controls whose navigation cursor and
/// committed selection are independent, such as a multiple-choice popup.</summary>
public interface IDrawingSemanticVirtualItemActions
{
    bool FocusSemanticVirtualItem(int index);
    bool InvokeSemanticVirtualItem(int index);
}
