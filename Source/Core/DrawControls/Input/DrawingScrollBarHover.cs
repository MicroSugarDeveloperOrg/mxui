using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Template-owned hover subscriptions. Hosts and their content acquire no presentation state.</summary>
internal static class DrawingScrollBarHover
{
    internal static IDisposable[] Listen(DrawingElement owner, Action<bool, bool> update)
    {
        void Pointer(object? sender, DrawingRoutedPointerEventArgs e)
        {
            var boundary = e.Pointer.Phase is PointerPhase.Entered or PointerPhase.Exited;
            var mouse = e.Pointer.Device == PointerDeviceType.Mouse;
            // Coordinate-free enter/exit comes from scene hover revalidation, not touch.
            if (!mouse && !(e.Pointer.Device == PointerDeviceType.Unknown && boundary && owner.VisualRoot is IDrawingPointerPresence)) return;
            var inside = boundary && owner.VisualRoot is IDrawingPointerPresence scene ? scene.IsMouseOver(owner) :
                e.GetPosition(owner) is Point point && new Rect(0, 0, owner.LayoutRect.Width, owner.LayoutRect.Height).Contains(point.X, point.Y);
            update(inside && owner.IsInputEnabled && owner.IsVisible, mouse);
        }
        return new[]
        {
            DrawingTree.AddHandler(owner, DrawingInputRoutedEvents.PointerEntered, Pointer, handledEventsToo: true),
            DrawingTree.AddHandler(owner, DrawingInputRoutedEvents.PointerMoved, Pointer, handledEventsToo: true),
            DrawingTree.AddHandler(owner, DrawingInputRoutedEvents.PointerExited, Pointer, handledEventsToo: true)
        };
    }
}
