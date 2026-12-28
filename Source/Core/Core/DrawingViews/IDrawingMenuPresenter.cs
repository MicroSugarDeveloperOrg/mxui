namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingMenuPresenter : IDrawingBorrowedItemsPresenter
{
    IDisposable Attach(IDrawingMenuPresentationContext context);
    void EnsureVisible(IDrawingElement item);
}

/// <summary>Menu nodes keep their logical owner, commands and submenu state.</summary>
public interface IDrawingMenuPresentationContext
{
    bool IsActive { get; }
    IReadOnlyList<IDrawingElement> Items { get; }
    Orientation Orientation { get; }
    event EventHandler? Changed;
}
