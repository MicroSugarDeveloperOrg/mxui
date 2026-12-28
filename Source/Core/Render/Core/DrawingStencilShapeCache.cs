namespace MicroSugar.Mxui.Rendering;

/// <summary>Flattened figures of small immutable paths, shared by the GPU stencil passes.
/// Shapes stay in local coordinates, so a translated path reuses its geometry while the
/// tolerance still follows the device scale.</summary>
internal sealed class DrawingStencilShapeCache
{
    internal const int MaximumShapes = 64, MaximumCommands = 64, MaximumPoints = 256;
    private readonly Dictionary<(DrawingPath Path, double Tolerance), Shape> _shapes = new();

    /// <param name="Figures">Flattened figures in local coordinates.</param>
    /// <param name="FloatCount">X/Y values needed to draw every figure as a triangle fan.</param>
    internal readonly record struct Shape(List<DrawingPathHitTest.FlattenedFigure> Figures, int FloatCount);

    internal Shape Get(DrawingPath path, double tolerance)
    {
        var key = (path, tolerance);
        var cacheable = path.Commands.Count <= MaximumCommands;
        if (cacheable && _shapes.TryGetValue(key, out var cached)) return cached;

        var figures = DrawingPathHitTest.Flatten(path.Commands, tolerance, 65536);
        var floatCount = 0;
        var pointCount = 0;
        foreach (var figure in figures)
        {
            pointCount += figure.Points.Count;
            floatCount += Math.Max(0, figure.Points.Count - 2) * 6;
        }
        var shape = new Shape(figures, floatCount);
        if (cacheable && pointCount <= MaximumPoints)
        {
            if (_shapes.Count == MaximumShapes) _shapes.Remove(_shapes.Keys.First());
            _shapes.Add(key, shape);
        }
        return shape;
    }

    internal void Clear() => _shapes.Clear();
}
