namespace MicroSugar.Mxui.DrawControls;

// Standard InputElement tap events, bubbling from the tapped element (see DrawingInputRoutedEvents.Tapped).
public abstract partial class DrawingElement
{
    public event EventHandler<DrawingRoutedPointerEventArgs>? Tapped;
    public event EventHandler<DrawingRoutedPointerEventArgs>? DoubleTapped;
    public event EventHandler<DrawingRoutedPointerEventArgs>? RightTapped;
    internal void RaiseTapEvent(int kind, DrawingRoutedPointerEventArgs args)
    {
        if (IsDisposed) return;
        (kind switch { 0 => Tapped, 1 => DoubleTapped, _ => RightTapped })?.Invoke(this, args);
    }
}

// Standard InputElement.ContextRequested: raised along the bubbling context request (right click, Shift+F10 / menu
// key, long press); setting Handled suppresses the ContextMenu / ContextFlyout.
public abstract partial class DrawingElement
{
    public event EventHandler<DrawingContextRequestedEventArgs>? ContextRequested;
    internal void RaiseContextRequested(DrawingContextRequestedEventArgs args) { if (!IsDisposed) ContextRequested?.Invoke(this, args); }
}
