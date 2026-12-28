using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Headless;

public sealed partial class HeadlessSceneHost
{
    private void Pointer(Point p, PointerPhase phase, MouseButton button, ModifierKeys modifiers, int? touch = null,
        double? dx = null, double? dy = null)
    {
        using var clock = Enter();
        var e = new PointerEventArgs(phase, touch.HasValue ? PointerDeviceType.Touch : PointerDeviceType.Mouse)
        {
            X = p.X, Y = p.Y, PointerId = touch, Button = button, Modifiers = modifiers,
            DeltaX = dx, DeltaY = dy, Timestamp = Time.TotalMilliseconds
        };
        switch (phase)
        {
            case PointerPhase.Moved: Scene.OnPointerMoved(e); break;
            case PointerPhase.Pressed: Scene.OnPointerPressed(e); break;
            case PointerPhase.Released: Scene.OnPointerReleased(e); break;
            case PointerPhase.WheelChanged: Scene.OnPointerWheelChanged(e); break;
        }
    }

    public void MouseMove(Point position, ModifierKeys modifiers = default)
        => Pointer(position, PointerPhase.Moved, MouseButton.None, modifiers);
    public void MouseDown(Point position, MouseButton button = MouseButton.Left, ModifierKeys modifiers = default)
        => Pointer(position, PointerPhase.Pressed, button, modifiers);
    public void MouseUp(Point position, MouseButton button = MouseButton.Left, ModifierKeys modifiers = default)
        => Pointer(position, PointerPhase.Released, button, modifiers);
    public void MouseWheel(Point position, double deltaY, double deltaX = 0, ModifierKeys modifiers = default)
        => Pointer(position, PointerPhase.WheelChanged, MouseButton.None, modifiers, dx: deltaX, dy: deltaY);
    public void TouchDown(Point position, int id = 0) => Pointer(position, PointerPhase.Pressed, MouseButton.Left, default, id);
    public void TouchMove(Point position, int id = 0) => Pointer(position, PointerPhase.Moved, MouseButton.None, default, id);
    public void TouchUp(Point position, int id = 0) => Pointer(position, PointerPhase.Released, MouseButton.Left, default, id);

    public void KeyDown(Key key, ModifierKeys modifiers = default)
    {
        using var clock = Enter();
        Scene.OnKeyDown(new KeyEventArgs(key, modifiers));
    }
    public void KeyUp(Key key, ModifierKeys modifiers = default)
    {
        using var clock = Enter();
        Scene.OnKeyUp(new KeyEventArgs(key, modifiers));
    }
    public void KeyPress(Key key, ModifierKeys modifiers = default)
    {
        KeyDown(key, modifiers);
        KeyUp(key, modifiers);
    }
    public void KeyTextInput(string text)
    {
        using var clock = Enter();
        Scene.OnTextInput(new TextInputEventArgs(text));
    }

    public void Click(IDrawingElement element)
    {
        using var clock = Enter();
        var bounds = DrawingVisualGeometry.GetBounds(Scene, element)
            ?? throw new InvalidOperationException("Element is outside the mounted scene.");
        var point = new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        MouseMove(point);
        var hit = Scene.HitTest(point);
        if (hit is null || !DrawingVisualGeometry.Contains(element, hit))
            throw new InvalidOperationException("Element center is hidden, clipped or not hit-testable.");
        MouseDown(point);
        MouseUp(point);
    }

    public IDrawingSemanticElement Find(string name, DrawingSemanticRole? role = null)
    {
        using var clock = Enter();
        var stack = new Stack<IDrawingElement>();
        stack.Push(Scene);
        IDrawingSemanticElement? match = null;
        while (stack.Count != 0)
        {
            foreach (var child in DrawingSemanticTree.GetChildren(stack.Pop()))
            {
                stack.Push(child);
                if (child.SemanticName != name || role.HasValue && child.SemanticRole != role.Value) continue;
                if (match is not null) throw new InvalidOperationException($"Ambiguous semantic name: {name}");
                match = child;
            }
        }
        return match ?? throw new InvalidOperationException($"No matching semantic element: {name}");
    }
}
