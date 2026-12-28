using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard InputElement events raised by DrawingScene (see DrawingInputRoutedEvents): pointer capture loss,
// press-and-hold, cancellable focus changes and committed text input. Each is a CLR event on every element of the route.
public abstract partial class DrawingElement
{
    /// <summary>Raise Holding for touch and pen presses held in place (default true).</summary>
    public static readonly BindableProperty<DrawingElement, bool> IsHoldingEnabledProperty =
        BindableProperty<DrawingElement, bool>.Create(nameof(IsHoldingEnabled), true);
    /// <summary>Also raise Holding for a held left mouse button (default false).</summary>
    public static readonly BindableProperty<DrawingElement, bool> IsHoldWithMouseEnabledProperty =
        BindableProperty<DrawingElement, bool>.Create(nameof(IsHoldWithMouseEnabled), false);
    public bool IsHoldingEnabled { get => GetValue(IsHoldingEnabledProperty); set => SetValue(IsHoldingEnabledProperty, value); }
    public bool IsHoldWithMouseEnabled { get => GetValue(IsHoldWithMouseEnabledProperty); set => SetValue(IsHoldWithMouseEnabledProperty, value); }

    internal EventHandler<DrawingRoutedPointerEventArgs>? PointerCaptureLostHandlers;
    internal EventHandler<DrawingHoldingEventArgs>? HoldingHandlers;
    internal EventHandler<DrawingFocusChangingEventArgs>? LosingFocusHandlers, GettingFocusHandlers;
    internal EventHandler<DrawingTextInputEventArgs>? TextInputHandlers;

    public event EventHandler<DrawingRoutedPointerEventArgs>? PointerCaptureLost { add => PointerCaptureLostHandlers += value; remove => PointerCaptureLostHandlers -= value; }
    public event EventHandler<DrawingHoldingEventArgs>? Holding { add => HoldingHandlers += value; remove => HoldingHandlers -= value; }
    public event EventHandler<DrawingFocusChangingEventArgs>? LosingFocus { add => LosingFocusHandlers += value; remove => LosingFocusHandlers -= value; }
    public event EventHandler<DrawingFocusChangingEventArgs>? GettingFocus { add => GettingFocusHandlers += value; remove => GettingFocusHandlers -= value; }
    public event EventHandler<DrawingTextInputEventArgs>? TextInput { add => TextInputHandlers += value; remove => TextInputHandlers -= value; }

    internal EventHandler<DrawingTouchPadGestureEventArgs>? MagnifyHandlers, RotateHandlers, SwipeHandlers;
    internal EventHandler<DrawingPointerCaptureChangingEventArgs>? PointerCaptureChangingHandlers;
    internal EventHandler<DrawingRoutedEventArgs>? ContextCanceledHandlers;
    public event EventHandler<DrawingTouchPadGestureEventArgs>? PointerTouchPadGestureMagnify { add => MagnifyHandlers += value; remove => MagnifyHandlers -= value; }
    public event EventHandler<DrawingTouchPadGestureEventArgs>? PointerTouchPadGestureRotate { add => RotateHandlers += value; remove => RotateHandlers -= value; }
    public event EventHandler<DrawingTouchPadGestureEventArgs>? PointerTouchPadGestureSwipe { add => SwipeHandlers += value; remove => SwipeHandlers -= value; }
    public event EventHandler<DrawingPointerCaptureChangingEventArgs>? PointerCaptureChanging { add => PointerCaptureChangingHandlers += value; remove => PointerCaptureChangingHandlers -= value; }
    public event EventHandler<DrawingRoutedEventArgs>? ContextCanceled { add => ContextCanceledHandlers += value; remove => ContextCanceledHandlers -= value; }

    internal EventHandler<DrawingRequestBringIntoViewEventArgs>? RequestBringIntoViewHandlers;
    public event EventHandler<DrawingRequestBringIntoViewEventArgs>? RequestBringIntoView { add => RequestBringIntoViewHandlers += value; remove => RequestBringIntoViewHandlers -= value; }
    /// <summary>Asks enclosing scroll viewers to show this element (standard Control.BringIntoView).</summary>
    public void BringIntoView() => BringIntoView(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height));
    /// <summary>Asks enclosing scroll viewers to show <paramref name="targetRect"/> in this element's coordinates.</summary>
    public void BringIntoView(Rect targetRect)
    {
        if (IsDisposed) return;
        DrawingTree.RaiseEvent(this, DrawingInputRoutedEvents.RequestBringIntoView, new DrawingRequestBringIntoViewEventArgs(this, targetRect));
    }

    internal void RaiseInputEvent<T>(EventHandler<T>? handlers, T args) where T : EventArgs
    {
        if (!IsDisposed) handlers?.Invoke(this, args);
    }
}
