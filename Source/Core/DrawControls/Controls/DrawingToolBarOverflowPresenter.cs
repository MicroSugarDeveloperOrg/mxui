namespace MicroSugar.Mxui.DrawControls;

/// <summary>Visual-only overflow content. Item ownership stays with the ToolBar.</summary>
public class DrawingToolBarOverflowPresenter : DrawingStack, IDrawingBorrowedItemsPresenter
{
    private readonly DrawingBorrowedItemsPresentation _presentation;
    public DrawingToolBarOverflowPresenter() : base(DrawingChildRelationship.Visual) => _presentation = new(this);
    public bool IsBorrowedChild(IDrawingElement child) => _presentation.IsBorrowedChild(child);
    public void PresentItems(IReadOnlyList<IDrawingElement> items) => _presentation.PresentItems(items);
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(_presentation.Dispose); cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }
}
