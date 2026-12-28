using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Android;

/// <summary>Android ButtonState describes buttons still held, not the button changed by
/// ACTION_UP. Retain the observed DOWN button for its matching release.</summary>
internal sealed class AndroidPointerButtonState
{
    private readonly Dictionary<int, MouseButton> _pressed = new();

    internal MouseButton Observe(PointerPhase phase, int pointerId, MouseButton held)
    {
        switch (phase)
        {
            case PointerPhase.Pressed:
                if (held == MouseButton.None) _pressed.Remove(pointerId);
                else _pressed[pointerId] = held;
                return held;
            case PointerPhase.Released:
                return _pressed.Remove(pointerId, out var changed) ? changed : held;
            case PointerPhase.Cancelled:
                _pressed.Remove(pointerId);
                break;
        }
        return MouseButton.None;
    }

    internal void Reset() => _pressed.Clear();
}
