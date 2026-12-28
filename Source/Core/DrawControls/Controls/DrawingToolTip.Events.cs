namespace MicroSugar.Mxui.DrawControls;

/// <summary>A tooltip is about to open for <see cref="DrawingRoutedEventArgs.Source"/>; Cancel keeps it closed for
/// the current hover, focus or click (standard CancelRoutedEventArgs).</summary>
public sealed class DrawingToolTipOpeningEventArgs : DrawingRoutedEventArgs
{
    public bool Cancel { get; set; }
}

// Standard ToolTip.ToolTipOpening / ToolTipClosing, raised directly on the element that owns the attached tooltip
// when the tooltip service opens or closes it. Explicit DrawingToolTip.ShowAt calls do not raise them.
public partial class DrawingToolTip
{
    public static readonly DrawingRoutedEvent<DrawingToolTipOpeningEventArgs> ToolTipOpeningEvent =
        DrawingRoutedEvent.Register<DrawingToolTipOpeningEventArgs>("ToolTipOpening", typeof(DrawingElement), DrawingRoutingStrategy.Direct);
    public static readonly DrawingRoutedEvent<DrawingRoutedEventArgs> ToolTipClosingEvent =
        DrawingRoutedEvent.Register<DrawingRoutedEventArgs>("ToolTipClosing", typeof(DrawingElement), DrawingRoutingStrategy.Direct);
    /// <summary>Handles ToolTipOpening on <paramref name="element"/>; dispose the result to remove the handler.</summary>
    public static IDisposable AddToolTipOpeningHandler(IDrawingElement element, EventHandler<DrawingToolTipOpeningEventArgs> handler)
        => DrawingTree.AddHandler(element, ToolTipOpeningEvent, handler);
    /// <summary>Handles ToolTipClosing on <paramref name="element"/>; dispose the result to remove the handler.</summary>
    public static IDisposable AddToolTipClosingHandler(IDrawingElement element, EventHandler<DrawingRoutedEventArgs> handler)
        => DrawingTree.AddHandler(element, ToolTipClosingEvent, handler);
    internal static bool RaiseToolTipOpening(DrawingElement target)
    {
        var args = new DrawingToolTipOpeningEventArgs();
        DrawingTree.RaiseEvent(target, ToolTipOpeningEvent, args);
        return !args.Cancel;
    }
    internal static void RaiseToolTipClosing(DrawingElement target) => DrawingTree.RaiseEvent(target, ToolTipClosingEvent, new DrawingRoutedEventArgs());
}
