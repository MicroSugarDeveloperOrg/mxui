using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A routed drawing pointer event; Pointer coordinates are local to OriginalSource.</summary>
public sealed class DrawingRoutedPointerEventArgs : DrawingRoutedEventArgs
{
    public DrawingRoutedPointerEventArgs(PointerEventArgs pointer)
        => Pointer = pointer ?? throw new ArgumentNullException(nameof(pointer));

    public PointerEventArgs Pointer { get; }

    // A composite control may handle default input on behalf of the deepest
    // element. This is independent of the public event source and coordinates.
    internal IDrawingElement? DefaultTarget { get; init; }
    internal PointerEventArgs? DefaultPointer { get; init; }
    internal PointerEventArgs? GetDefaultPointer(IDrawingElement node)
        => ReferenceEquals(node, DefaultTarget ?? OriginalSource) ? DefaultPointer ?? Pointer : null;
    private Dictionary<IDrawingElement, Point>? _positions;

    /// <summary>Get coordinates on the source-to-root path captured by the first position query.
    /// A child scrolling during dispatch must not change the same event's ancestor coordinates.</summary>
    public Point? GetPosition(IDrawingElement relativeTo)
    {
        if (relativeTo is null) throw new ArgumentNullException(nameof(relativeTo));
        if (OriginalSource is null) throw new InvalidOperationException("The event has not been raised yet.");
        if (Pointer.X is not double x || Pointer.Y is not double y) return null;
        if (_positions is null)
        {
            _positions = new();
            for (var current = OriginalSource; current is not null; current = current.VisualParent)
            {
                _positions.Add(current, new Point(x, y));
                if (!DrawingPresentation.TryToParent(current, new Point(x, y), out var parent))
                {
                    var displayed = DrawingPresentation.GetTransform(current).TransformPoint(new Point(x, y));
                    parent = new Point(displayed.X + current.LayoutRect.X, displayed.Y + current.LayoutRect.Y);
                }
                x = parent.X; y = parent.Y;
            }
        }
        return _positions.TryGetValue(relativeTo, out var position) ? position : throw new ArgumentException("The element is not on the pointer event's visual path.", nameof(relativeTo));
    }
}
