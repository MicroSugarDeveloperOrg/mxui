namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional lifetime boundary for borrowed visual children. Template cleanup must
/// not dispose these children. Keep the identity valid until their visual relationship is withdrawn.</summary>
public interface IDrawingBorrowedChildSource : IDrawingElement
{
    bool IsBorrowedChild(IDrawingElement child);
}

/// <summary>A visual-only host for borrowed items. Preserve logical ownership and template chrome.
/// PresentItems replaces only borrowed membership, never disposes items, and rejects foreign parents.
/// An empty list withdraws all borrowed visuals, including after a partial presentation failure.</summary>
public interface IDrawingBorrowedItemsPresenter : IDrawingContainer, IDrawingBorrowedChildSource
{
    void PresentItems(IReadOnlyList<IDrawingElement> items);
}
