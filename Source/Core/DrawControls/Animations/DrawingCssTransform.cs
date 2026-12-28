using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public enum DrawingCssTransformKind { Translate, Scale, Rotate, Skew, Matrix }

/// <summary>A compiled transform function. Angles are radians; lists retain rotation winding.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssTransformFunction
{
    public DrawingCssTransformKind Kind { get; }
    internal double[] Values { get; }
    internal DrawingLength[]? Lengths { get; }
    public DrawingCssTransformFunction(DrawingCssTransformKind kind, params double[] values)
    { Kind = kind; Values = (double[])values.Clone(); }
    public static DrawingCssTransformFunction Translate(DrawingLength x, DrawingLength y) => new(x, y);
    private DrawingCssTransformFunction(DrawingLength x, DrawingLength y)
    {
        if (!DrawingLength.IsFinite(x) || !DrawingLength.IsFinite(y)) throw new ArgumentException("Translation needs finite lengths.");
        Kind = DrawingCssTransformKind.Translate; Values = new double[2]; Lengths = new[] { x, y };
    }
    internal DrawingCssTransformFunction Resolve(DrawingElement target)
    {
        if (Lengths is null) return this;
        var root = Lengths.Any(length => length.Rem != 0) ? DrawingFontMetrics.RootFontSize(target, false) : 0;
        return new(Kind, Lengths[0].WithContext(target).Resolve(target.LayoutRect.Width, target.FontSize, root),
            Lengths[1].WithContext(target).Resolve(target.LayoutRect.Height, target.FontSize, root));
    }
    internal DrawingTransform Matrix => Kind switch {
        DrawingCssTransformKind.Translate => DrawingTransform.Translation(Values[0], Values[1]),
        DrawingCssTransformKind.Scale => DrawingTransform.Scaling(Values[0], Values[1]),
        DrawingCssTransformKind.Rotate => DrawingTransform.Rotation(Values[0]),
        DrawingCssTransformKind.Skew => DrawingTransform.Skew(Values[0], Values[1]),
        _ => new(Values[0], Values[1], Values[2], Values[3], Values[4], Values[5]) };
}

[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssTransformValue : IBindableValueDeclaration, IDrawingCssContextValue, IDrawingCssInputs
{
    IEnumerable<object> IDrawingCssInputs.CssInputs => _functions.SelectMany(function=>function.Lengths??[]).SelectMany(length=>length.Expression?.Inputs??[]);
    private readonly DrawingCssTransformFunction[] _functions;
    public DrawingCssTransformValue(params DrawingCssTransformFunction[] functions) => _functions = (DrawingCssTransformFunction[])functions.Clone();
    internal bool Contextual => _functions.Any(function => function.Lengths is not null);
    internal DrawingCssTransformValue ResolveFunctions(DrawingElement target) => Contextual ? new(_functions.Select(function => function.Resolve(target)).ToArray()) : this;
    public object Resolve(DrawingElement target, BindableProperty property) => ResolveFunctions(target).Matrix;
    public object Evaluate(BindableObject target, BindableProperty property)
        => target is DrawingElement element && property.PropertyType == typeof(DrawingTransform)
            ? new DrawingCssContextValueSource(this, element, property,
                _functions.Any(function => function.Lengths?.Any(length => length.Em != 0 || length.Rem != 0) == true),
                _functions.Any(function => function.Lengths?.Any(length => length.IsPercentage && length.Value != 0) == true))
            : throw new ArgumentException("A transform needs a drawing transform property.");
    internal DrawingTransform Matrix
    {
        get { var result = DrawingTransform.Identity; foreach (var f in _functions) result = result.Concat(f.Matrix); return result; }
    }
    internal static DrawingCssTransformValue FromMatrix(DrawingTransform m) => new(new DrawingCssTransformFunction(
        DrawingCssTransformKind.Matrix, m.M11, m.M12, m.M21, m.M22, m.OffsetX, m.OffsetY));
    internal static DrawingCssTransformValue Interpolate(DrawingCssTransformValue a, DrawingCssTransformValue b, double p)
    {
        var functions = new List<DrawingCssTransformFunction>();
        var count = Math.Max(a._functions.Length, b._functions.Length);
        for (var i = 0; i < count; i++)
        {
            var x = i < a._functions.Length ? a._functions[i] : Identity(b._functions[i]);
            var y = i < b._functions.Length ? b._functions[i] : Identity(a._functions[i]);
            if (x.Kind != y.Kind || x.Kind == DrawingCssTransformKind.Matrix)
            {
                var left = DrawingTransform.Identity; var right = DrawingTransform.Identity;
                for (var j = i; j < a._functions.Length; j++) left = left.Concat(a._functions[j].Matrix);
                for (var j = i; j < b._functions.Length; j++) right = right.Concat(b._functions[j].Matrix);
                var m = InterpolateMatrix(left, right, p);
                functions.Add(FromMatrix(m)._functions[0]); break;
            }
            functions.Add(new(x.Kind, x.Values.Zip(y.Values, (v, w) => v + (w - v) * p).ToArray()));
        }
        return new(functions.ToArray());
    }
    private static DrawingCssTransformFunction Identity(DrawingCssTransformFunction f) => f.Kind switch {
        DrawingCssTransformKind.Scale => new(f.Kind, 1, 1),
        DrawingCssTransformKind.Matrix => FromMatrix(DrawingTransform.Identity)._functions[0],
        _ => new(f.Kind, new double[f.Values.Length]) };
    public static DrawingTransform InterpolateMatrix(DrawingTransform a, DrawingTransform b, double p)
    {
        // Reflection paths crossing a singular matrix cannot be represented by DrawingTransform.
        if (Math.Sign(a.M11 * a.M22 - a.M12 * a.M21) != Math.Sign(b.M11 * b.M22 - b.M12 * b.M21)) return p < .5 ? a : b;
        // Decompose affine matrices into translation, rotation, shear and signed scale.
        double[] Decompose(DrawingTransform m) {
            var sx = Math.Sqrt(m.M11 * m.M11 + m.M12 * m.M12);
            var angle = Math.Atan2(m.M12, m.M11); var det = m.M11 * m.M22 - m.M12 * m.M21;
            return new[] { m.OffsetX, m.OffsetY, angle, sx, det / sx, (m.M11 * m.M21 + m.M12 * m.M22) / (sx * sx) };
        }
        var x = Decompose(a); var y = Decompose(b);
        if (y[2] - x[2] > Math.PI) x[2] += 2 * Math.PI;
        if (x[2] - y[2] > Math.PI) y[2] += 2 * Math.PI;
        var v = x.Zip(y, (l, r) => l + (r - l) * p).ToArray();
        return DrawingTransform.Translation(v[0], v[1]).Concat(DrawingTransform.Rotation(v[2]))
            .Concat(new DrawingTransform(v[3], 0, v[5] * v[3], v[4], 0, 0));
    }
}
