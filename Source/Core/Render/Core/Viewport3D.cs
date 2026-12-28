using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Engine-independent 3D viewport. Scene objects belong to the renderer, not the UI children collection.</summary>
public class Viewport3D : RenderSurfaceView, IPointerTarget
{
    private InteractionCollection<Viewport3D>? _interactions;
    private InteractionDispatcher<Viewport3D>? _dispatcher;

    /// <summary>Custom camera and picking gestures. Unclaimed input continues to the pointer events.</summary>
    public InteractionCollection<Viewport3D> ViewportInteractions
    {
        get
        {
            if (_interactions is null)
            {
                _interactions = new(CreateDefaultViewportInteractions);
                _dispatcher = new(_interactions, this);
                _interactions.Changed += (_, _) => _dispatcher.Cancel();
            }
            return _interactions;
        }
    }

    /// <summary>Viewports have no built-in camera. The renderer or application chooses its controls.</summary>
    public static IEnumerable<Interaction<Viewport3D>> CreateDefaultViewportInteractions()
        => Array.Empty<Interaction<Viewport3D>>();

    public event EventHandler<PointerEventArgs>? PointerPressed, PointerMoved, PointerReleased, PointerEntered,
        PointerExited, PointerWheelChanged, PointerCancelled;

    public void OnPointerPressed(PointerEventArgs? e = null) => Dispatch(e, PointerPhase.Pressed, PointerPressed);
    public void OnPointerMoved(PointerEventArgs? e = null) => Dispatch(e, PointerPhase.Moved, PointerMoved);
    public void OnPointerReleased(PointerEventArgs? e = null) => Dispatch(e, PointerPhase.Released, PointerReleased);
    public void OnPointerEntered(PointerEventArgs? e = null) => PointerEntered?.Invoke(this, e ?? new(PointerPhase.Entered, PointerDeviceType.Unknown));
    public void OnPointerExited(PointerEventArgs? e = null) => PointerExited?.Invoke(this, e ?? new(PointerPhase.Exited, PointerDeviceType.Unknown));
    public void OnPointerWheelChanged(PointerEventArgs? e = null) => Dispatch(e, PointerPhase.WheelChanged, PointerWheelChanged);
    public void OnPointerCancelled(PointerEventArgs? e = null) => Dispatch(e, PointerPhase.Cancelled, PointerCancelled);

    private void Dispatch(PointerEventArgs? input, PointerPhase phase, EventHandler<PointerEventArgs>? fallback)
    {
        if (_dispatcher is { } dispatcher && _interactions!.Count > 0 && !IsDisposed)
        {
            if (phase == PointerPhase.Cancelled || phase == PointerPhase.Released && (input?.X is null || input.Y is null))
            {
                if (dispatcher.IsOwned && (input?.PointerId is not int id || dispatcher.Owns(id)))
                {
                    dispatcher.Cancel();
                    if (input is not null) input.Handled = true;
                    return;
                }
            }
            else if (input is { X: double x, Y: double y })
            {
                var sample = new InteractionPointerInput(input, new Point(x, y));
                var claimed = phase switch
                {
                    PointerPhase.Pressed => !input.Handled && dispatcher.Press(sample) is not null,
                    PointerPhase.Moved => dispatcher.Move(sample) || !input.Handled && dispatcher.Hover(sample),
                    PointerPhase.Released => dispatcher.Release(sample),
                    PointerPhase.WheelChanged => !input.Handled && dispatcher.Wheel(sample),
                    _ => false
                };
                if (claimed) { input.Handled = true; return; }
            }
        }
        fallback?.Invoke(this, input ?? new(phase, PointerDeviceType.Unknown));
    }

    protected override void OnDispose(bool disposing)
    {
        try { if (disposing) _dispatcher?.Cancel(); }
        finally { base.OnDispose(disposing); }
    }
}
