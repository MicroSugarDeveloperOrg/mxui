using MicroSugar.Mxui.Markup;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Immutable managed geometry value. Safe to share between controls, resources and frames.</summary>
[XamlValue("geometry")]
public sealed class DrawingGeometry : IDrawingGeometry
{
    public DrawingPath Path { get; }
    public IReadOnlyList<DrawingPathCommand> Commands => Path.Commands;
    public DrawingFillRule FillRule { get; }
    public Rect? Bounds => Path.Bounds;
    public DrawingGeometry(IDrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        if (fillRule is not DrawingFillRule.NonZero and not DrawingFillRule.EvenOdd)
            throw new ArgumentOutOfRangeException(nameof(fillRule));
        Path = DrawingPath.FromPath(path); FillRule = fillRule;
    }
    public static DrawingGeometry Freeze(IDrawingGeometry geometry)
    {
        if (geometry is null) throw new ArgumentNullException(nameof(geometry));
        return geometry as DrawingGeometry ?? new DrawingGeometry(geometry, geometry.FillRule);
    }
    /// <summary>Invariant path mini-language: F0/F1 and M,L,H,V,C,S,Q,T,A,Z, including relative forms.
    /// Curves are converted into the existing line/cubic command contract.</summary>
    public static DrawingGeometry Parse(string data) => DrawingGeometryParser.Parse(data);
    public static DrawingGeometry Rectangle(Rect bounds, CornerRadius radius = default)
        => new(new DrawingPathBuilder().AddRoundedRectangle(bounds, radius).Build());
    public static DrawingGeometry Ellipse(Rect bounds) => new(new DrawingPathBuilder().AddEllipse(bounds).Build());
    public static DrawingGeometry Group(IEnumerable<IDrawingGeometry> geometries,
        DrawingFillRule fillRule = DrawingFillRule.EvenOdd)
    {
        if (geometries is null) throw new ArgumentNullException(nameof(geometries));
        var commands = new List<DrawingPathCommand>();
        foreach (var geometry in geometries)
        {
            if (geometry is null) throw new ArgumentException("Null geometry.", nameof(geometries));
            var snapshot = Freeze(geometry);
            if (commands.Count + snapshot.Commands.Count > DrawingGeometryParser.MaximumCommands)
                throw new InvalidOperationException("Geometry group command budget exceeded.");
            commands.AddRange(snapshot.Commands);
        }
        return new(new DrawingPath(commands.ToArray()), fillRule);
    }
    public DrawingGeometry Transform(DrawingTransform transform) => new(Path.Transform(transform), FillRule);
    public DrawingGeometry Combine(IDrawingGeometry other, DrawingPathBooleanOperation operation)
    {
        var snapshot = Freeze(other ?? throw new ArgumentNullException(nameof(other)));
        return new(Path.Combine(snapshot.Path, operation, FillRule, snapshot.FillRule));
    }
    public bool FillContains(Point point) => Path.FillContains(point, FillRule);
}
