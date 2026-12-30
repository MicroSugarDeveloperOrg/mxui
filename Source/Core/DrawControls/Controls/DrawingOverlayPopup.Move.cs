using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingOverlayPopup
{
    /// <summary>Enables moving a dialog by its marked handles.</summary>
    public static readonly BindableProperty<DrawingOverlayPopup, bool> CanMoveProperty =
        BindableProperty<DrawingOverlayPopup, bool>.Create(nameof(CanMove), false,
            propertyChanged: static (popup, _, enabled) => popup.ConfigureMove(enabled));

    /// <summary>Whether the user can move this dialog within the available viewport.</summary>
    public bool CanMove { get => GetValue(CanMoveProperty); set => SetValue(CanMoveProperty, value); }

    /// <summary>Marks a visual as a drag handle in a movable dialog.</summary>
    public static readonly BindableProperty<DrawingElement, bool> IsMoveHandleProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached("IsMoveHandle", false);

    /// <summary>Gets whether the element serves as a dialog move handle.</summary>
    public static bool GetIsMoveHandle(DrawingElement element) => element.GetValue(IsMoveHandleProperty);
    /// <summary>Marks or unmarks a dialog move handle.</summary>
    public static void SetIsMoveHandle(DrawingElement element, bool value) => element.SetValue(IsMoveHandleProperty, value);

    static DrawingOverlayPopup() => DrawingInteractionDefaults.Register(typeof(DrawingOverlayPopup),
        static () => new[] { new MoveInteraction() });

    private sealed class MoveState
    {
        internal Point Offset, Pending;
        internal Rect Placement, Region;
        internal IDisposable[]? Handlers;
        internal IDisposable? Frame;
        internal PointerEventArgs? Press;
        internal MoveInteraction? Gesture;
    }

    private MoveState? _movement;
    private MoveState Movement => _movement ??= new();

    internal bool UsesMovePlacement => _movement is { } state &&
        (state.Handlers is not null || !state.Offset.Equals(Point.Zero) || state.Frame is not null);

    private void ConfigureMove(bool enabled)
    {
        if (this is DrawingDrawer or DrawingImagePreview or DrawingNotification or DrawingMessage) return;
        if (!enabled) { DetachMoveHandlers(); return; }
        Movement.Handlers =
        [
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, PressHandle),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, CaptureEnded, handledEventsToo: true),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCaptureLost, CaptureEnded, handledEventsToo: true)
        ];
        InvalidateArrange();
    }

    private void CaptureEnded(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (ReferenceEquals(args.OriginalSource, this) && InteractionDispatcher?.Owns(args.Pointer.PointerId ?? 0) == true) CancelInteractions();
    }

    private void DetachMoveHandlers()
    {
        if (_movement?.Handlers is not { } handlers) return;
        _movement.Handlers = null;
        foreach (var handler in handlers) handler.Dispose();
        CancelInteractions();
    }

    internal static DrawingOverlayPopup? MoveOwner(IDrawingElement? source)
    {
        bool handle = false;
        for (var node = source; node is not null; node = node.VisualParent)
        {
            if (node is DrawingOverlayPopup popup) return handle && popup._movement?.Handlers is not null ? popup : null;
            if (node.Focusable || node is IDrawingPointerInputOwner { OwnsPointerInput: true }) return null;
            if (node is DrawingElement element && GetIsMoveHandle(element)) handle = true;
        }
        return null;
    }

    private void PressHandle(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (args.Handled || !IsInputEnabled || args.OriginalSource is not { } source ||
            MoveOwner(source) != this || VisualRoot is not DrawingScene scene || args.GetPosition(scene) is not Point position) return;
        Movement.Press = args.Pointer;
        try
        {
            var input = new InteractionPointerInput(args.Pointer, position);
            var dispatcher = InteractionDispatcher;
            if (dispatcher?.Press(input) is not { } gesture) return;
            args.Handled = true;
            if (!dispatcher.Owns(input.PointerId)) return;
            Movement.Gesture = gesture as MoveInteraction;
            // The scene already captured the pressed descendant. Transfer ownership so a
            // template change or leaving the title cannot redirect the remaining events.
            if (!scene.TryTransferPointerCapture(input.PointerId, source, this)) CancelInteractions();
        }
        finally { Movement.Press = null; }
    }

    private sealed class MoveInteraction() : GestureInteraction<DrawingInteractionContext>(
        new PointerGesture(PointerGestureAction.Drag, modifiers: null, devices: PointerGestureDevices.All))
    {
        private Point _start, _origin;
        internal Point OriginalOffset;
        internal bool Moving;
        private double _threshold;

        protected internal override bool OnPressed(DrawingInteractionContext context, InteractionPointerInput input)
        {
            var popup = (DrawingOverlayPopup)context.Element;
            if (popup._movement?.Press is not { } pointer || !Gesture.Matches(input)) return false;
            _start = input.Position;
            OriginalOffset = popup.Movement.Frame is null ? popup.Movement.Offset : popup.Movement.Pending;
            _origin = new Point(popup.LayoutRect.X - popup.Movement.Region.X - popup.Movement.Placement.X,
                popup.LayoutRect.Y - popup.Movement.Region.Y - popup.Movement.Placement.Y);
            Moving = false;
            _threshold = 4;
            if (input.Device == PointerDeviceType.Mouse && popup.VisualRoot is DrawingScene { Window: { } window })
            {
                var settings = new WindowChromeRequest(WindowChromeAction.Settings, WindowChromeRole.Client, pointer);
                window.Handler?.Invoke(WindowChromeRequest.Command, settings);
                _threshold = settings.DragDistance;
            }
            return true;
        }

        protected internal override bool OnMoved(DrawingInteractionContext context, InteractionPointerInput input)
        {
            var popup = (DrawingOverlayPopup)context.Element;
            if (popup.VisualRoot is not DrawingScene { LastPointerPosition: Point current }) return false;
            var dx = current.X - _start.X;
            var dy = current.Y - _start.Y;
            if (!Moving && (input.Device == PointerDeviceType.Mouse
                ? Math.Max(Math.Abs(dx), Math.Abs(dy)) <= _threshold
                : Math.Abs(dx) + Math.Abs(dy) < DrawingScene.ContactPanThreshold)) return true;
            Moving = true;
            popup.MoveTo(new Point(_origin.X + dx, _origin.Y + dy));
            return true;
        }

        protected internal override bool OnReleased(DrawingInteractionContext context, InteractionPointerInput input)
        {
            OnCanceled(context);
            return true;
        }

        protected internal override void OnCanceled(DrawingInteractionContext context)
        {
            var popup = (DrawingOverlayPopup)context.Element;
            popup.Movement.Gesture = null;
            if (!Moving) return;

            // Commit the clamped position only at the end of the gesture. A resize
            // or input pane appearing later must not overwrite the user's offset.
            var state = popup.Movement;
            var pending = state.Frame is not null;
            var visible = pending ? popup.OffsetBounds(state.Pending) : popup.LayoutRect;
            var offset = new Point(visible.X - state.Region.X - state.Placement.X,
                visible.Y - state.Region.Y - state.Placement.Y);
            if (pending) state.Pending = offset;
            else state.Offset = offset;
        }
    }

    private bool CancelMove()
    {
        if (_movement?.Gesture is not { Moving: true } move) return false;
        CancelInteractions();
        MoveTo(move.OriginalOffset);
        return true;
    }

    private void ResetMove()
    {
        if (_movement is null) return;
        if (Movement.Handlers is not null) CancelInteractions();
        Movement.Frame?.Dispose();
        Movement.Frame = null;
        Movement.Pending = Movement.Offset = Point.Zero;
    }

    internal Rect PlaceWithOffset(Rect bounds, Rect region)
    {
        Movement.Placement = bounds;
        Movement.Region = region;
        return OffsetBounds(Movement.Offset);
    }

    private Rect OffsetBounds(Point offset) => DrawingPopupHost.FitPopupToRegion(new Rect(
        Movement.Placement.X + offset.X, Movement.Placement.Y + offset.Y,
        Movement.Placement.Width, Movement.Placement.Height), Movement.Region);

    private void MoveTo(Point offset)
    {
        Movement.Pending = offset;
        if (Movement.Frame is not null || VisualRoot is not DrawingScene scene) return;
        Movement.Frame = scene.ScheduleBeforeRender(this, ApplyMove, () => Movement.Frame = null);
        if (Movement.Frame is null) ApplyMove();
    }

    private void ApplyMove()
    {
        Movement.Frame = null;
        if (!IsOpen || IsDisposed || VisualParent is null) return;
        Movement.Offset = Movement.Pending;
        var previous = LayoutRect;
        DrawingFlowLayout.ArrangePhysical(this, OffsetBounds(Movement.Offset));
        ((IDrawingPopupPlacementObserver)this).OnPopupPlaced(previous, LayoutRect);
    }
}
