using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

// Standard MenuItem.PointerEnteredItem / PointerExitedItem: bubbling routed events raised by a menu item when the pointer
// enters or leaves it, so a menu (or any ancestor) can observe item hover with one handler. The CLR events report the
// item's own transitions. Raised once per hover transition (not per pointer move).
public partial class DrawingMenuItem
{
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> PointerEnteredItemEvent =
        DrawingRoutedEvent.Register<DrawingRoutedPointerEventArgs>(nameof(PointerEnteredItem), typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> PointerExitedItemEvent =
        DrawingRoutedEvent.Register<DrawingRoutedPointerEventArgs>(nameof(PointerExitedItem), typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
    /// <summary>The pointer entered this item.</summary>
    public event EventHandler<PointerEventArgs>? PointerEnteredItem;
    /// <summary>The pointer left this item.</summary>
    public event EventHandler<PointerEventArgs>? PointerExitedItem;

    private void RaisePointerItem(bool entered, PointerEventArgs e)
    {
        if (IsDisposed) return;
        (entered ? PointerEnteredItem : PointerExitedItem)?.Invoke(this, e);
        DrawingTree.RaiseEvent(this, entered ? PointerEnteredItemEvent : PointerExitedItemEvent, new DrawingRoutedPointerEventArgs(e));
    }
}
