using System.Collections;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Template-local realization and scrolling; selection remains on the selector.</summary>
public interface IDrawingListBoxPresenter : IDrawingElement
{
    IDisposable Attach(IDrawingListBoxPresentationContext context);
    void Synchronize();
    void SynchronizeContainers();
    void RefreshItems();
    double ViewportHeight { get; }
    void ScrollIntoView(int index);
    IDrawingSemanticSelectionItemElement? GetSemanticItem(int index);
}

/// <summary>Read-only functional view. Borrowed data and template scope must not be disposed.</summary>
public interface IDrawingListBoxPresentationContext
{
    bool IsActive { get; }
    IEnumerable Items { get; }
    IDrawingElement Scope { get; }
    IDrawingDataTemplate? ItemTemplate { get; }
    IDrawingItemsPanelTemplate? ItemsPanel { get; }
    double ItemExtent { get; }
    double Height { get; }
    IDrawingSemanticSelectionElement? SelectionOwner { get; }
    bool IsSemanticVisible { get; }
    bool IsSelected(int index);
    bool Select(int index, bool extend = false, bool toggle = false);
    bool SelectSemantic(int index, bool selected, bool addToSelection);
    /// <summary>Synchronizes a container's bound selection value, like a programmatic owner change;
    /// use Select for an input gesture. Retired contexts ignore both operations.</summary>
    void SetSelected(int index, bool selected);
    /// <summary>Registers a generated node with the current template; never registers borrowed data.</summary>
    void OwnGeneratedElement(IDrawingElement element);
}
