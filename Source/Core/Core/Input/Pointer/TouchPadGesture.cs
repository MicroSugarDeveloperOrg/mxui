namespace MicroSugar.Mxui.Input;

/// <summary>Touchpad gesture recognized by the platform (not by touch contacts).</summary>
public enum TouchPadGestureKind { Magnify, Rotate, Swipe }

/// <summary>A platform touchpad gesture step at an optional pointer position (logical pixels, surface coordinates).
/// Magnify: DeltaX is the relative scale change (0.1 = 10 % larger). Rotate: DeltaX is degrees, counter-clockwise
/// positive. Swipe: DeltaX / DeltaY give the direction.</summary>
public sealed class TouchPadGestureEventArgs(TouchPadGestureKind kind, double deltaX, double deltaY = 0) : EventArgs
{
    public TouchPadGestureKind Kind { get; } = kind;
    public double DeltaX { get; } = double.IsNaN(deltaX) || double.IsInfinity(deltaX) ? throw new ArgumentOutOfRangeException(nameof(deltaX)) : deltaX;
    public double DeltaY { get; } = double.IsNaN(deltaY) || double.IsInfinity(deltaY) ? throw new ArgumentOutOfRangeException(nameof(deltaY)) : deltaY;
    public double? X { get; init; }
    public double? Y { get; init; }
    public ModifierKeys Modifiers { get; init; }
    public bool Handled { get; set; }
}

/// <summary>Receives platform touchpad gestures (macOS magnify/rotate/swipe, GTK touchpad pinch/swipe,
/// Windows and browser synthesized pinch). Platforms without a touchpad gesture source never call it.</summary>
public interface ITouchPadGestureTarget
{
    void OnTouchPadGesture(TouchPadGestureEventArgs e);
}
