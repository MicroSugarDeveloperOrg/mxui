namespace MicroSugar.Mxui.GTK4.Rendering;

// One input lease, one widget. Store GTK units so a DPI change does not leave
// stale DIP coordinates. Motion/enter already supply widget-local coordinates.
internal sealed class Gtk4PointerPosition
{
    private Point? _position;

    internal void Track(double x, double y)
        => _position = double.IsFinite(x) && double.IsFinite(y) ? new Point(x, y) : null;

    internal Point? Get(double width, double height)
        => _position is { } point && point.X >= 0 && point.Y >= 0 &&
           point.X < width && point.Y < height ? point : null;

    internal void Clear() => _position = null;
}
