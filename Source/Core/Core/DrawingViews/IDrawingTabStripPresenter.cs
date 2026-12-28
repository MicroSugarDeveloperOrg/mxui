using System.Collections;
using System.Collections.Specialized;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingTabStripPresenter : IDrawingElement
{
    IDisposable Attach(IDrawingTabPresentationContext context);
    void RecordSourceChange(NotifyCollectionChangedEventArgs change);
    void RefreshHeaders();
    void RefreshPresentation(object? item = null);
    void SynchronizeLayout();
    void SynchronizeSelection();
    void SynchronizeCloseButtons();
    double ScrollOffset { get; }
    void ScrollBy(double delta);
    int HitTestItem(Point position);
    IDrawingSemanticSelectionItemElement? GetSemanticItem(int index);
}

/// <summary>Tab membership, selection, close/reorder eligibility and data templates remain authoritative here.</summary>
public interface IDrawingTabPresentationContext
{
    bool IsActive { get; }
    IEnumerable Items { get; }
    int SelectedIndex { get; }
    Dock TabStripPlacement { get; }
    bool IsTabCloseEnabled { get; }
    bool IsTabReorderEnabled { get; }
    IDrawingDataTemplate? HeaderTemplate { get; }
    IDrawingDataTemplate? ItemTemplate { get; }
    IDrawingSemanticSelectionElement? SelectionOwner { get; }
    bool Select(int index);
    bool CloseTab(int index);
    bool MoveTab(int fromIndex, int toIndex);
    bool SelectSemanticIndex(int index, bool selected, bool addToSelection);
    void HandleKey(KeyEventArgs args);
}
