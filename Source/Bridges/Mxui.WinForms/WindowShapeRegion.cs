using System.Drawing;
using System.Drawing.Drawing2D;

namespace MicroSugar.Mxui.WinForms;

internal static class WindowShapeRegion
{
    // Union regions explicitly: overlapping primitives must never become holes,
    // regardless of GDI's default fill mode or a primitive's contour direction.
    internal static Region Build(WindowShape shape, int width, int height)
    {
        var region = new Region(); region.MakeEmpty();
        try
        {
            using var path = new GraphicsPath(FillMode.Winding);
            foreach (var primitive in shape.Primitives)
            {
                path.Reset();
                switch (primitive)
                {
                    case WindowShapeRectangle rectangle:
                        var r = rectangle.Bounds;
                        region.Union(new RectangleF((float)(r.X * width), (float)(r.Y * height),
                            (float)(r.Width * width), (float)(r.Height * height)));
                        continue;
                    case WindowShapeEllipse ellipse:
                        path.AddEllipse((float)((ellipse.Center.X - ellipse.RadiusX) * width),
                            (float)((ellipse.Center.Y - ellipse.RadiusY) * height),
                            (float)(2 * ellipse.RadiusX * width), (float)(2 * ellipse.RadiusY * height));
                        break;
                    case WindowShapePolygon polygon:
                        path.AddPolygon(polygon.Points.Select(point => new PointF((float)(point.X * width), (float)(point.Y * height))).ToArray());
                        break;
                }
                region.Union(path);
            }
            return region;
        }
        catch { region.Dispose(); throw; }
    }
}
