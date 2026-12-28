using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Drag events of drawn elements. They start at the nearest element with <see cref="DrawingDragDrop.AllowDropProperty"/>
/// (or a control that accepts the data itself), tunnel from the root and bubble back, and stop when one element sets Handled.</summary>
public sealed class DrawingDragEventArgs : DrawingRoutedEventArgs
{
    private readonly DragEventArgs _drag;
    private readonly Point _position;

    internal DrawingDragEventArgs(DragEventArgs drag, IDrawingElement? builtInTarget)
    { _drag = drag; _position = new(drag.X, drag.Y); BuiltInTarget = builtInTarget; }

    /// <summary>The control that takes the data by itself, such as a text box or an element with a DropCommand.</summary>
    internal IDrawingElement? BuiltInTarget { get; }
    internal bool IsAcceptedByControl { get; set; }

    public DragData Data => _drag.Data;
    /// <summary>The answer of the element that handles the event. None when nobody answers.</summary>
    public DragEffect Effect { get; set; }
    /// <inheritdoc cref="DragEventArgs.Modifiers"/>
    public ModifierKeys Modifiers => _drag.Modifiers;
    /// <inheritdoc cref="DragEventArgs.AllowedEffects"/>
    public DragEffect AllowedEffects => _drag.AllowedEffects;
    /// <summary>The element the drag started from. Null for a drag that comes from another application.</summary>
    public object? DragSource => _drag.Source;
    /// <summary>The pointer position in the coordinates of an element of the same scene, in DIP.</summary>
    public Point GetPosition(IDrawingElement relativeTo)
        => DrawingScene.ToLocal(_position, relativeTo ?? throw new ArgumentNullException(nameof(relativeTo)));
}

/// <summary>Subscribe with <see cref="DrawingTree.AddHandler{TArgs}(IDrawingElement, DrawingRoutedEvent{TArgs}, EventHandler{TArgs}, bool)"/>.
/// Use the tunnel phase to act before an inner control that accepts the data itself.</summary>
public static class DrawingDragRoutedEvents
{
    public static readonly DrawingRoutedEvent<DrawingDragEventArgs> DragEnter = Register(nameof(DragEnter));
    public static readonly DrawingRoutedEvent<DrawingDragEventArgs> DragOver = Register(nameof(DragOver));
    public static readonly DrawingRoutedEvent<DrawingDragEventArgs> DragLeave = Register(nameof(DragLeave));
    public static readonly DrawingRoutedEvent<DrawingDragEventArgs> Drop = Register(nameof(Drop));

    // Registered for the life of the process. Controls answer before handlers of the same element and of its parents.
    private static readonly IDisposable[] BuiltIn =
    {
        Accept(DragEnter), Accept(DragOver),
        DrawingTree.RegisterClassHandler<IDrawingElement, DrawingDragEventArgs>(Drop, static (element, args) =>
        {
            if (!ReferenceEquals(element, args.BuiltInTarget)) return;
            args.Effect = DrawingScene.DropOn(element, args.Data.Data, args.GetPosition(element)) ? DragEffect.Copy : DragEffect.None;
            args.Handled = true;
        }, DrawingRoutingStrategy.Bubble)
    };

    private static DrawingRoutedEvent<DrawingDragEventArgs> Register(string name)
        => DrawingRoutedEvent.Register<DrawingDragEventArgs>(name, typeof(IDrawingElement), DrawingRoutingStrategy.Tunnel | DrawingRoutingStrategy.Bubble);

    private static IDisposable Accept(DrawingRoutedEvent<DrawingDragEventArgs> routedEvent)
        => DrawingTree.RegisterClassHandler<IDrawingElement, DrawingDragEventArgs>(routedEvent, static (element, args) =>
        {
            if (!ReferenceEquals(element, args.BuiltInTarget)) return;
            args.Effect = DragEffect.Copy; args.Handled = args.IsAcceptedByControl = true;
        }, DrawingRoutingStrategy.Bubble);
}
