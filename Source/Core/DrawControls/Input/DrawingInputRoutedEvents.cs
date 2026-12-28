using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Routed input events emitted by DrawingScene after hit testing and capture selection. Pointer press, move,
/// release, wheel and cancel, key down and up, and text input tunnel from the root to the target and then bubble back
/// (Avalonia-style): add a handler with <see cref="DrawingRoutingStrategy.Tunnel"/> to act before the target and before
/// the scene's own defaults (focus traversal, popup dismissal, access keys, context menu key, pointer capture).</summary>
public static class DrawingInputRoutedEvents
{
    public static readonly DrawingRoutedEvent<DrawingRoutedKeyEventArgs> KeyDown =
        DrawingRoutedEvent.Register<DrawingRoutedKeyEventArgs>(nameof(KeyDown), typeof(IDrawingElement), TunnelBubble);
    public static readonly DrawingRoutedEvent<DrawingRoutedKeyEventArgs> KeyUp =
        DrawingRoutedEvent.Register<DrawingRoutedKeyEventArgs>(nameof(KeyUp), typeof(IDrawingElement), TunnelBubble);
    /// <summary>Tunnel phase: before popup dismissal, data drag, pointer capture and button activation.</summary>
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> PointerPressed =
        InputPointer(nameof(PointerPressed));
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> PointerMoved =
        InputPointer(nameof(PointerMoved));
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> PointerReleased =
        InputPointer(nameof(PointerReleased));
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> PointerEntered =
        DrawingRoutedEvent.Register<DrawingRoutedPointerEventArgs>(nameof(PointerEntered), typeof(IDrawingElement), DrawingRoutingStrategy.Direct);
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> PointerExited =
        DrawingRoutedEvent.Register<DrawingRoutedPointerEventArgs>(nameof(PointerExited), typeof(IDrawingElement), DrawingRoutingStrategy.Direct);
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> PointerWheelChanged =
        InputPointer(nameof(PointerWheelChanged));
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> PointerCancelled =
        InputPointer(nameof(PointerCancelled));
    /// <summary>A press and release on the same element without moving past the tap slop (standard Tapped).</summary>
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> Tapped = Pointer(nameof(Tapped));

    // A short, unclaimed contact activation. Public Tapped retains its own gesture semantics.
    internal static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> ContactTapped = Pointer(nameof(ContactTapped));
    internal static bool IsContactPointer(PointerDeviceType device)
        => device is PointerDeviceType.Touch or PointerDeviceType.Pen;
    /// <summary>A second tap on the same element within the double-tap time and slop.</summary>
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> DoubleTapped = Pointer(nameof(DoubleTapped));
    /// <summary>A right-button press (raised before the context menu opens).</summary>
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> RightTapped = Pointer(nameof(RightTapped));

    /// <summary>The element lost pointer capture (release, cancellation, transfer or a new capture); raised directly on it.</summary>
    public static readonly DrawingRoutedEvent<DrawingRoutedPointerEventArgs> PointerCaptureLost =
        DrawingRoutedEvent.Register<DrawingRoutedPointerEventArgs>(nameof(PointerCaptureLost), typeof(IDrawingElement), DrawingRoutingStrategy.Direct);
    /// <summary>Press-and-hold (standard Holding); see IsHoldingEnabled / IsHoldWithMouseEnabled.</summary>
    public static readonly DrawingRoutedEvent<DrawingHoldingEventArgs> Holding =
        DrawingRoutedEvent.Register<DrawingHoldingEventArgs>(nameof(Holding), typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
    public static readonly DrawingRoutedEvent<DrawingFocusChangingEventArgs> LosingFocus =
        DrawingRoutedEvent.Register<DrawingFocusChangingEventArgs>(nameof(LosingFocus), typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
    public static readonly DrawingRoutedEvent<DrawingFocusChangingEventArgs> GettingFocus =
        DrawingRoutedEvent.Register<DrawingFocusChangingEventArgs>(nameof(GettingFocus), typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
    public static readonly DrawingRoutedEvent<DrawingTextInputEventArgs> TextInput =
        DrawingRoutedEvent.Register<DrawingTextInputEventArgs>(nameof(TextInput), typeof(IDrawingElement), TunnelBubble);

    /// <summary>Raised by DrawingElement.BringIntoView; enclosing scroll viewers reveal the target as it bubbles.</summary>
    public static readonly DrawingRoutedEvent<DrawingRequestBringIntoViewEventArgs> RequestBringIntoView =
        DrawingRoutedEvent.Register<DrawingRequestBringIntoViewEventArgs>(nameof(RequestBringIntoView), typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
    public static readonly DrawingRoutedEvent<DrawingTouchPadGestureEventArgs> PointerTouchPadGestureMagnify =
        DrawingRoutedEvent.Register<DrawingTouchPadGestureEventArgs>(nameof(PointerTouchPadGestureMagnify), typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
    public static readonly DrawingRoutedEvent<DrawingTouchPadGestureEventArgs> PointerTouchPadGestureRotate =
        DrawingRoutedEvent.Register<DrawingTouchPadGestureEventArgs>(nameof(PointerTouchPadGestureRotate), typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
    public static readonly DrawingRoutedEvent<DrawingTouchPadGestureEventArgs> PointerTouchPadGestureSwipe =
        DrawingRoutedEvent.Register<DrawingTouchPadGestureEventArgs>(nameof(PointerTouchPadGestureSwipe), typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
    /// <summary>Raised directly on the capture owner before capture moves to another element; cancellable.</summary>
    public static readonly DrawingRoutedEvent<DrawingPointerCaptureChangingEventArgs> PointerCaptureChanging =
        DrawingRoutedEvent.Register<DrawingPointerCaptureChangingEventArgs>(nameof(PointerCaptureChanging), typeof(IDrawingElement), DrawingRoutingStrategy.Direct);
    /// <summary>A press-and-hold that reached Holding continued into another gesture: a long-press menu should not open.</summary>
    public static readonly DrawingRoutedEvent<DrawingRoutedEventArgs> ContextCanceled =
        DrawingRoutedEvent.Register<DrawingRoutedEventArgs>(nameof(ContextCanceled), typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);

    // The registrations live for the process lifetime. Legacy callbacks remain one leaf dispatch.
    private static readonly IDisposable[] LegacyHandlers;

    static DrawingInputRoutedEvents()
    {
        LegacyHandlers = new IDisposable[]
        {
            // Input bindings come before an element's own key handling: defaults declared as bindings, and the
            // application's bindings, can replace what a control would otherwise do with the key.
            // On the focused element (the source) this is DrawingElement.PreprocessKey, which a direct OnKeyDown also uses.
            DrawingTree.RegisterLeadingClassHandler<DrawingRoutedKeyEventArgs>(KeyDown, static (element, args) =>
            {
                var own = ReferenceEquals(args.Source, args.OriginalSource);
                if (element is DrawingElement drawing)
                {
                    if (own ? drawing.PreprocessKey(args.Key, true) :
                        drawing.TryInvokeInputBinding(args.Key, false, args.OriginalSource) || drawing.InteractionDispatcher is { } dispatcher && dispatcher.Key(args.Key))
                    { args.Key.Handled = true; args.Handled = true; }
                }
                else if (element is Input.IInputBindingHost host && host.TryInvokeInputBinding(args.Key)) args.Handled = true;
            }, DrawingRoutingStrategy.Bubble),
            // Stateful interactions (DrawingElement.Interactions): key release on every element of the bubbling route,
            // pointer input on the element that owns it (as OnPointer* does).
            DrawingTree.RegisterLeadingClassHandler<DrawingRoutedKeyEventArgs>(KeyUp, static (element, args) =>
            {
                if (element is not DrawingElement drawing) return;
                var handled = ReferenceEquals(args.Source, args.OriginalSource) ? drawing.PreprocessKey(args.Key, false)
                    : drawing.InteractionDispatcher is { } dispatcher && dispatcher.KeyUp(args.Key);
                if (handled) { args.Key.Handled = true; args.Handled = true; }
            }, DrawingRoutingStrategy.Bubble),
            InteractionPointerHandler(PointerPressed, PointerPhase.Pressed),
            InteractionPointerHandler(PointerMoved, PointerPhase.Moved),
            InteractionPointerHandler(PointerReleased, PointerPhase.Released),
            // Pointer bindings (click, double click, right click, wheel) likewise come before an element's own handling.
            PointerBindingHandler(Tapped, PointerGestureAction.Click), PointerBindingHandler(RightTapped, PointerGestureAction.Click),
            PointerBindingHandler(DoubleTapped, PointerGestureAction.DoubleClick), PointerBindingHandler(PointerWheelChanged, PointerGestureAction.Wheel),
            DrawingTree.RegisterClassHandler<IDrawingElement, DrawingRoutedKeyEventArgs>(KeyDown,
                (element, args) => { if (ReferenceEquals(args.Source, args.OriginalSource))
                { element.OnKeyDown(args.Key); args.Handled = args.Key.Handled; } }),
            DrawingTree.RegisterClassHandler<IDrawingElement, DrawingRoutedKeyEventArgs>(KeyUp,
                (element, args) => { if (ReferenceEquals(args.Source, args.OriginalSource))
                { element.OnKeyUp(args.Key); args.Handled = args.Key.Handled; } }),
            // The scene is where pointer input enters. Its own methods start the routing, so they are not a default action:
            // calling them for an event that targets the scene (its empty space with a background) would route it forever.
            DrawingTree.RegisterClassHandler<IDrawingElement, DrawingRoutedPointerEventArgs>(PointerPressed,
                (element, args) => { if (DefaultPointer(element, args) is { } pointer) element.OnPointerPressed(pointer); }),
            DrawingTree.RegisterClassHandler<IDrawingElement, DrawingRoutedPointerEventArgs>(PointerMoved,
                (element, args) => { if (DefaultPointer(element, args) is { } pointer) element.OnPointerMoved(pointer); }),
            DrawingTree.RegisterClassHandler<IDrawingElement, DrawingRoutedPointerEventArgs>(PointerReleased,
                (element, args) => { if (DefaultPointer(element, args) is { } pointer) element.OnPointerReleased(pointer); }),
            DrawingTree.RegisterClassHandler<IDrawingElement, DrawingRoutedPointerEventArgs>(PointerEntered,
                (element, args) => { if (DefaultPointer(element, args) is { } pointer) element.OnPointerEntered(pointer); }),
            DrawingTree.RegisterClassHandler<IDrawingElement, DrawingRoutedPointerEventArgs>(PointerExited,
                (element, args) => { if (DefaultPointer(element, args) is { } pointer) element.OnPointerExited(pointer); }),
            DrawingTree.RegisterClassHandler<IDrawingElement, DrawingRoutedPointerEventArgs>(PointerWheelChanged,
                (element, args) => { if (DefaultPointer(element, args) is { } pointer)
                    { element.OnPointerWheelChanged(pointer); args.Handled |= pointer.Handled; } }),
            DrawingTree.RegisterClassHandler<IDrawingElement, DrawingRoutedPointerEventArgs>(PointerCancelled,
                (element, args) => { if (DefaultPointer(element, args) is { } pointer) element.OnPointerCancelled(pointer); }),
            // Tap events are bubbling CLR events on every element of the route (sender = that element).
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingRoutedPointerEventArgs>(Tapped, static (element, args) => element.RaiseTapEvent(0, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingRoutedPointerEventArgs>(DoubleTapped, static (element, args) => element.RaiseTapEvent(1, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingRoutedPointerEventArgs>(RightTapped, static (element, args) => element.RaiseTapEvent(2, args)),
            DrawingTree.RegisterClassHandler<DrawingDataGridCell, DrawingRoutedPointerEventArgs>(PointerPressed, static (cell, args) => cell.OwnerGrid?.RaiseCellPointerPressed(cell, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingRoutedPointerEventArgs>(PointerCaptureLost, static (element, args) => element.RaiseInputEvent(element.PointerCaptureLostHandlers, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingHoldingEventArgs>(Holding, static (element, args) => element.RaiseInputEvent(element.HoldingHandlers, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingFocusChangingEventArgs>(LosingFocus, static (element, args) => element.RaiseInputEvent(element.LosingFocusHandlers, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingFocusChangingEventArgs>(GettingFocus, static (element, args) => element.RaiseInputEvent(element.GettingFocusHandlers, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingTextInputEventArgs>(TextInput, static (element, args) => element.RaiseInputEvent(element.TextInputHandlers, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingTouchPadGestureEventArgs>(PointerTouchPadGestureMagnify, static (element, args) => element.RaiseInputEvent(element.MagnifyHandlers, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingTouchPadGestureEventArgs>(PointerTouchPadGestureRotate, static (element, args) => element.RaiseInputEvent(element.RotateHandlers, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingTouchPadGestureEventArgs>(PointerTouchPadGestureSwipe, static (element, args) => element.RaiseInputEvent(element.SwipeHandlers, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingPointerCaptureChangingEventArgs>(PointerCaptureChanging, static (element, args) => element.RaiseInputEvent(element.PointerCaptureChangingHandlers, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingRoutedEventArgs>(ContextCanceled, static (element, args) => element.RaiseInputEvent(element.ContextCanceledHandlers, args)),
            DrawingTree.RegisterClassHandler<DrawingElement, DrawingRequestBringIntoViewEventArgs>(RequestBringIntoView, static (element, args) => element.RaiseInputEvent(element.RequestBringIntoViewHandlers, args)),
            // The event bubbles, so handlers on the target and nearer elements can mark it handled before a viewer scrolls.
            DrawingTree.RegisterClassHandler<DrawingScrollViewer, DrawingRequestBringIntoViewEventArgs>(RequestBringIntoView, static (viewer, args) =>
            { if (!args.Handled && !viewer.IsDisposed && !ReferenceEquals(viewer, args.TargetObject) && !args.TargetObject.IsDisposed) viewer.BringIntoView(args.TargetObject, args.TargetRect); })
        };
    }

    private static IDisposable InteractionPointerHandler(DrawingRoutedEvent<DrawingRoutedPointerEventArgs> routedEvent, PointerPhase phase)
        => DrawingTree.RegisterLeadingClassHandler<DrawingRoutedPointerEventArgs>(routedEvent, (element, args) =>
        {
            if (element is DrawingElement drawing && args.GetDefaultPointer(element) is { } pointer && drawing.PreprocessPointer(pointer, phase)) args.Handled = true;
        }, DrawingRoutingStrategy.Bubble);
    private static IDisposable PointerBindingHandler(DrawingRoutedEvent<DrawingRoutedPointerEventArgs> routedEvent, PointerGestureAction action)
        => DrawingTree.RegisterLeadingClassHandler<DrawingRoutedPointerEventArgs>(routedEvent, (element, args) =>
        {
            if (element is DrawingElement drawing && drawing.TryInvokePointerBinding(action, args.Pointer, args.OriginalSource)) args.Handled = true;
        }, DrawingRoutingStrategy.Bubble);
    private static PointerEventArgs? DefaultPointer(IDrawingElement element, DrawingRoutedPointerEventArgs args)
        => element is IDrawingScene ? null : args.GetDefaultPointer(element);
    private const DrawingRoutingStrategy TunnelBubble = DrawingRoutingStrategy.Tunnel | DrawingRoutingStrategy.Bubble;
    private static DrawingRoutedEvent<DrawingRoutedPointerEventArgs> Pointer(string name)
        => DrawingRoutedEvent.Register<DrawingRoutedPointerEventArgs>(name, typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
    private static DrawingRoutedEvent<DrawingRoutedPointerEventArgs> InputPointer(string name)
        => DrawingRoutedEvent.Register<DrawingRoutedPointerEventArgs>(name, typeof(IDrawingElement), TunnelBubble);

    public static void RaiseKeyDown(IDrawingElement target, KeyEventArgs key) => RaiseKey(target, KeyDown, key, TunnelBubble);
    public static void RaiseKeyUp(IDrawingElement target, KeyEventArgs key) => RaiseKey(target, KeyUp, key, TunnelBubble);
    /// <summary>One phase of key down, for the scene's defaults between the tunnel and bubble phases.</summary>
    internal static void RaiseKeyDown(IDrawingElement target, KeyEventArgs key, DrawingRoutingStrategy phases) => RaiseKey(target, KeyDown, key, phases);

    private static void RaiseKey(IDrawingElement target, DrawingRoutedEvent<DrawingRoutedKeyEventArgs> routedEvent, KeyEventArgs key, DrawingRoutingStrategy phases)
    {
        var args = new DrawingRoutedKeyEventArgs(key) { Handled = key.Handled };
        try { DrawingTree.RaiseEvent(target, routedEvent, args, phases); }
        finally { key.Handled = args.Handled; }
    }

    public static void RaisePointer(IDrawingElement target,
        DrawingRoutedEvent<DrawingRoutedPointerEventArgs> routedEvent, PointerEventArgs pointer)
    {
        RaisePointer(target, routedEvent, pointer, null, null);
    }

    internal static void RaisePointer(IDrawingElement target,
        DrawingRoutedEvent<DrawingRoutedPointerEventArgs> routedEvent, PointerEventArgs pointer,
        IDrawingElement? defaultTarget, PointerEventArgs? defaultPointer, DrawingRoutingStrategy? phases = null)
    {
        var args = new DrawingRoutedPointerEventArgs(pointer)
        {
            Handled = pointer.Handled,
            DefaultTarget = defaultTarget,
            DefaultPointer = defaultPointer
        };
        try { DrawingTree.RaiseEvent(target, routedEvent, args, phases ?? routedEvent.Strategy); }
        finally { pointer.Handled |= args.Handled || defaultPointer?.Handled == true; }
    }
}
