using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A drag that coexists with the control's routed press, click and release (for example, a
/// sortable header). Change Gesture, disable or remove it through the control's Interactions.</summary>
public sealed class DrawingControlDrag : GestureInteraction<DrawingInteractionContext>
{
    private (int Id, MouseButton Button)? _pending, _active;

    /// <summary>Recognize a primary drag with any modifiers, including touch and pen contacts.</summary>
    public DrawingControlDrag(PointerGestureDevices devices = PointerGestureDevices.All)
        : base(new PointerGesture(PointerGestureAction.Drag, modifiers: null, devices: devices)) { }

    internal static void Register<T>(PointerGestureDevices devices = PointerGestureDevices.All) where T : DrawingElement
        => DrawingInteractionDefaults.Register(typeof(T), () => new[] { new DrawingControlDrag(devices) });

    // A header cannot consume the press: the same press still starts button activation. Confirm it
    // at the control's normal event position, with original source and nullable coordinates intact.
    protected internal override bool OwnsPointerAfterPress => false;
    protected internal override bool OnPressed(DrawingInteractionContext context, InteractionPointerInput input)
    {
        _pending = Gesture.Action == PointerGestureAction.Drag && Gesture.Matches(input)
            && (input.Device != PointerDeviceType.Mouse || input.Button == Gesture.Button)
            ? (input.PointerId, input.Button) : null;
        return false;
    }

    internal static DrawingControlDrag? Begin(DrawingElement element, PointerEventArgs args)
    {
        if (args.Handled) return null;
        var interactions = element.Interactions;
        for (var i = 0; i < interactions.Count; i++)
        {
            if (interactions[i] is not DrawingControlDrag { IsEnabled: true } drag ||
                drag._pending != (args.PointerId ?? 0, args.Button)) continue;
            drag._active = drag._pending;
            drag._pending = null;
            return drag;
        }
        return null;
    }

    internal bool End(PointerEventArgs args)
    {
        if (_active is not { } active || active.Id != (args.PointerId ?? 0) ||
            args.Button != MouseButton.None && args.Button != active.Button) return false;
        _active = null;
        return true;
    }
}
