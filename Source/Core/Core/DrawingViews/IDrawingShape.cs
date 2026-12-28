using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional precise local hit-test capability, after scene transforms and ancestor clips.</summary>
public interface IDrawingHitTestElement
{
    bool ContainsPoint(Point localPoint);
}

public interface IDrawingShape : IDrawingControl, IDrawingHitTestElement
{
    Brush? Fill { get; set; }
    Brush? Stroke { get; set; }
    double StrokeThickness { get; set; }
    ImageStretch Stretch { get; set; }
}

public interface IDrawingPathShape : IDrawingShape
{
    IDrawingGeometry? Data { get; set; }
}

public interface IDrawingRectangle : IDrawingShape { double RadiusX { get; set; } double RadiusY { get; set; } }
public interface IDrawingEllipse : IDrawingShape { }
public interface IDrawingLine : IDrawingShape { Point StartPoint { get; set; } Point EndPoint { get; set; } }
public interface IDrawingPolyline : IDrawingShape
{
    IReadOnlyList<Point> Points { get; set; }
    DrawingFillRule FillRule { get; set; }
}
public interface IDrawingPolygon : IDrawingPolyline { }
