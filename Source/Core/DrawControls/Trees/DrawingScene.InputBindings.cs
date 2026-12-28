namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    private void HandleInputBindings(KeyEventArgs args)
    {
        // Focused control first, then visual ancestors. No whole-scene scan or native-global registration.
        // Unhandled text/editor keys get first refusal through the normal routed key event.
        for (IDrawingElement? element = _focused ?? (IDrawingElement)this; element is not null; element = element.VisualParent)
            if (element is Input.IInputBindingHost scope && scope.TryInvokeInputBinding(args)) return;
    }
}
