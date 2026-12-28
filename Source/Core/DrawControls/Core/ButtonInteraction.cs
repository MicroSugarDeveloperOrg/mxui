using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

// State only: caller validates enablement, local coordinates and focus, then activates once.
internal sealed class ButtonInteraction
{
    private int? _pointer;
    private Key? _key;
    public bool Hovered { get; private set; }
    public bool HasPointer => _pointer.HasValue;
    public int? PointerId => _pointer;
    // A key held for release activation shows the pressed state; an immediate key does not.
    private bool _keyActivatesOnDown;
    public bool Pressed => _key.HasValue && !_keyActivatesOnDown || (_pointer.HasValue && Hovered);
    public void Move(bool inside) => Hovered = inside;
    public bool Down(int pointer, bool inside)
    {
        if (!inside || _pointer.HasValue || _key.HasValue) return false;
        _pointer = pointer; Hovered = true; return true;
    }
    public bool Up(int pointer, bool inside)
    {
        if (_pointer != pointer) return false;
        _pointer = null; Hovered = inside; return inside;
    }
    public bool Owns(int pointer) => _pointer == pointer;
    /// <summary>Starts a key activation; returns true when it activates now (<paramref name="activateOnDown"/>).</summary>
    public bool KeyDown(Key key, bool repeat, bool activateOnDown)
    {
        if (repeat || _key.HasValue || _pointer.HasValue) return false;
        _key = key; _keyActivatesOnDown = activateOnDown; return activateOnDown;
    }
    public bool OwnsKey(Key key) => _key == key;
    /// <summary>Ends the key activation; returns true when it activates on release.</summary>
    public bool KeyUp(Key key)
    {
        if (_key != key) return false;
        _key = null; return !_keyActivatesOnDown;
    }
    public void CancelKey() => _key = null;
    public void Cancel() { _pointer = null; _key = null; Hovered = false; }
}
