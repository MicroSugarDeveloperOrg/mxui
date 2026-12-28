using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Stage of a press-and-hold gesture (standard HoldingState).</summary>
public enum HoldingState { Started, Completed, Canceled }

/// <summary>A press held in place past the hold delay; Completed on release, Canceled on movement or loss of capture.
/// Handling Started suppresses the long-press context menu.</summary>
public sealed class DrawingHoldingEventArgs(HoldingState holdingState, PointerEventArgs pointer) : DrawingRoutedEventArgs
{
    public HoldingState HoldingState { get; } = holdingState;
    /// <summary>The press; coordinates are local to OriginalSource.</summary>
    public PointerEventArgs Pointer { get; } = pointer ?? throw new ArgumentNullException(nameof(pointer));
    public PointerDeviceType PointerType => Pointer.Device;
}

/// <summary>Raised before keyboard focus moves (LosingFocus on the old element, then GettingFocus on the new one).
/// Setting Cancel keeps focus where it is.</summary>
public sealed class DrawingFocusChangingEventArgs(IDrawingElement? oldFocusedElement, IDrawingElement? newFocusedElement) : DrawingRoutedEventArgs
{
    public IDrawingElement? OldFocusedElement { get; } = oldFocusedElement;
    public IDrawingElement? NewFocusedElement { get; } = newFocusedElement;
    public bool Cancel { get; set; }
}

/// <summary>Committed text arriving at the focused element, raised before an editor applies it.
/// Setting Handled stops the text from being inserted.</summary>
public sealed class DrawingTextInputEventArgs(string text) : DrawingRoutedEventArgs
{
    public string Text { get; } = text ?? throw new ArgumentNullException(nameof(text));
}

/// <summary>A platform touchpad gesture routed from the element under the pointer (standard PointerDeltaEventArgs:
/// Magnify Delta.X = relative scale change, Rotate Delta.X = degrees, Swipe Delta = direction).</summary>
public sealed class DrawingTouchPadGestureEventArgs(TouchPadGestureKind kind, Point delta, PointerEventArgs pointer) : DrawingRoutedEventArgs
{
    public TouchPadGestureKind Kind { get; } = kind;
    public Point Delta { get; } = delta;
    /// <summary>Position and modifiers; coordinates are local to OriginalSource.</summary>
    public PointerEventArgs Pointer { get; } = pointer ?? throw new ArgumentNullException(nameof(pointer));
}

/// <summary>Raised on the element holding pointer capture before capture moves to <see cref="NewCapture"/>;
/// setting Cancel keeps the capture.</summary>
public sealed class DrawingPointerCaptureChangingEventArgs(int pointerId, IDrawingElement? newCapture) : DrawingRoutedEventArgs
{
    public int PointerId { get; } = pointerId;
    public IDrawingElement? NewCapture { get; } = newCapture;
    public bool Cancel { get; set; }
}

/// <summary>An element asked its scrolling ancestors to show <see cref="TargetRect"/> (in <see cref="TargetObject"/>
/// coordinates). Each enclosing scroll viewer on the route scrolls unless a handler marks the event handled.</summary>
public sealed class DrawingRequestBringIntoViewEventArgs(IDrawingElement targetObject, Rect targetRect) : DrawingRoutedEventArgs
{
    public IDrawingElement TargetObject { get; } = targetObject ?? throw new ArgumentNullException(nameof(targetObject));
    public Rect TargetRect { get; } = targetRect;
}
