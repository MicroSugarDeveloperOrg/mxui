namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// How a drawing event travels through the visual tree (Avalonia <c>RoutingStrategies</c>). An event may combine
/// <see cref="Tunnel"/> and <see cref="Bubble"/>: the same arguments first tunnel from the root to the source, then bubble
/// back, and a handler chooses the phases it listens to (<c>DrawingTree.AddHandler(element, event, handler, routes)</c>).
/// </summary>
[Flags]
public enum DrawingRoutingStrategy
{
    Direct = 1,
    Tunnel = 2,
    Bubble = 4
}
