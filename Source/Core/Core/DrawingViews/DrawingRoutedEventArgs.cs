namespace MicroSugar.Mxui.DrawControls;

/// <summary>Mutable handling state and source information for one routed event dispatch.</summary>
public class DrawingRoutedEventArgs : EventArgs
{
    private bool _raised;

    public DrawingRoutedEvent? RoutedEvent { get; private set; }
    public IDrawingElement? OriginalSource { get; private set; }
    public IDrawingElement? Source { get; private set; }
    public bool Handled { get; set; }
    /// <summary>The phase being dispatched: Tunnel, Bubble, or Direct.</summary>
    public DrawingRoutingStrategy Route { get; private set; }

    internal void BeginRaise(DrawingRoutedEvent routedEvent, IDrawingElement originalSource)
    {
        if (_raised) throw new InvalidOperationException("Routed event arguments can be raised only once.");
        _raised = true;
        RoutedEvent = routedEvent;
        OriginalSource = originalSource;
    }

    internal void SetRoute(DrawingRoutingStrategy route) => Route = route;

    internal void SetCurrentSource(IDrawingElement source)
        => Source = this is DrawingRoutedPointerEventArgs ? OriginalSource : source;
}
