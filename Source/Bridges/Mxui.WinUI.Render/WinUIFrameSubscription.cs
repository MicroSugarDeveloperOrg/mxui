namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>Frame requests on a display callback that is raised for as long as somebody is subscribed.
/// The subscription is kept from frame to frame: one added while a callback runs can miss the next refresh, which
/// halves the frame rate. It ends with the first callback nobody asked for, and at once on Cancel.</summary>
internal sealed class WinUIFrameSubscription<TArgs>(Action<EventHandler<TArgs>> subscribe, Action<EventHandler<TArgs>> unsubscribe, Action<TArgs> frame)
{
    private EventHandler<TArgs>? _handler;
    internal bool IsRequested { get; private set; }
    internal bool IsSubscribed => _handler is not null;
    internal void Request()
    {
        if (IsRequested) return;
        IsRequested = true;
        if (_handler is not null) return;
        EventHandler<TArgs> handler = null!;
        // A callback already on its way may arrive after Cancel, even after a new subscription.
        handler = (_, args) => { if (ReferenceEquals(_handler, handler)) Raised(args); };
        _handler = handler;
        MicroSugar.Mxui.Rendering.DrawingFrameScheduling.Register(() => subscribe(handler), Cancel);
    }
    internal void Cancel()
    {
        IsRequested = false;
        if (_handler is not { } handler) return;
        _handler = null; unsubscribe(handler);
    }
    private void Raised(TArgs args)
    {
        if (!IsRequested) { Cancel(); return; }
        // A request made while drawing belongs to the next callback.
        IsRequested = false; frame(args);
    }
}
