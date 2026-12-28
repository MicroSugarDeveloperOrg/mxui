namespace MicroSugar.Mxui.Rendering;

public enum DrawingPathCommandKind { MoveTo, LineTo, CubicTo, Close }
[MicroSugar.Mxui.Markup.XamlValue("fill-rule")]
public enum DrawingFillRule { NonZero, EvenOdd }

/// <summary>Move/line use P1; cubic uses P1/P2 as controls and P3 as endpoint.</summary>
public readonly struct DrawingPathCommand
{
    public DrawingPathCommandKind Kind { get; }
    public Point P1 { get; }
    public Point P2 { get; }
    public Point P3 { get; }
    public DrawingPathCommand(DrawingPathCommandKind kind, Point p1 = default, Point p2 = default, Point p3 = default)
    { Kind = kind; P1 = p1; P2 = p2; P3 = p3; }
}
/// <summary>Backend-independent path commands, stable during each drawing call.
/// Coordinates must be finite; line/cubic/close commands require an active figure.</summary>
public interface IDrawingPath
{
    IReadOnlyList<DrawingPathCommand> Commands { get; }
}
