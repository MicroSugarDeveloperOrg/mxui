using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>
/// Standard XAML geometry objects, lowered at build time onto <c>DrawingGeometry</c>: EllipseGeometry and
/// RectangleGeometry use its factories; LineGeometry, PolylineGeometry and PathGeometry (Figures text or
/// PathFigure / segment objects) become path data; GeometryGroup groups; CombinedGeometry uses the boolean
/// combine. Every geometry accepts a <c>.Transform</c> property element. No geometry object type exists at runtime.
/// </summary>
internal static class DrawingXamlGeometryCompiler
{
    private const string Rendering = "global::MicroSugar.Mxui.Rendering.";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly HashSet<string> Geometries = new(StringComparer.Ordinal)
    { "PathGeometry", "EllipseGeometry", "RectangleGeometry", "LineGeometry", "PolylineGeometry", "GeometryGroup", "CombinedGeometry", "StreamGeometry" };

    internal static bool IsGeometry(XName name) => Geometries.Contains(name.LocalName) &&
        (name.NamespaceName == DrawingXamlObjectCompiler.XmlNamespace || DrawingXamlGridCompiler.IsMappedNamespace(name.NamespaceName, "MicroSugar.Mxui.Rendering"));

    /// <summary>The value kind of DrawingGeometry (its XAML value function is "geometry").</summary>
    internal static bool TryKind(out DrawingCssValueKind kind) => DrawingClrValueScope.TryFunction("geometry", out kind);

    internal static string Compile(XElement element, bool allowKey = false, int depth = 0)
    {
        if (!IsGeometry(element.Name) || depth > 32) throw new FormatException("Unknown geometry object or excessive nesting.");
        var name = element.Name.LocalName;
        var attributes = element.Attributes().Where(a => !a.IsNamespaceDeclaration && !(allowKey && a.Name == Xaml + "Key"))
            .ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.Ordinal);
        if (element.Attributes().Any(a => !a.IsNamespaceDeclaration && a.Name.Namespace != XNamespace.None && !(allowKey && a.Name == Xaml + "Key")))
            throw new FormatException("Geometry attributes have no namespace.");
        var children = element.Elements().ToList();
        string? transform = null;
        if (children.FirstOrDefault(c => c.Name.LocalName == name + ".Transform") is { } transformSection)
        {
            children.Remove(transformSection);
            var inner = transformSection.Elements().ToArray();
            if (inner.Length != 1) throw new FormatException($"{name}.Transform holds one transform.");
            transform = "(" + DrawingXamlTransformCompiler.Compile(inner[0]) + ").Value";
        }
        DrawingXamlStyleCompiler.RequireWhitespaceOnly(element);
        void Allow(params string[] names)
        {
            foreach (var key in attributes.Keys) if (!names.Contains(key)) throw new FormatException($"Unsupported {name} attribute: {key}.");
        }
        string expression;
        switch (name)
        {
            case "EllipseGeometry":
            {
                Allow("Center", "RadiusX", "RadiusY", "Rect");
                NoChildren(children, name);
                if (attributes.TryGetValue("Rect", out var rect)) expression = Rendering + "DrawingGeometry.Ellipse(" + RectLiteral(rect) + ")";
                else
                {
                    var (cx, cy) = attributes.TryGetValue("Center", out var center) ? Point(center) : (0, 0);
                    var rx = Number(attributes.GetValueOrDefault("RadiusX", "0")); var ry = Number(attributes.GetValueOrDefault("RadiusY", "0"));
                    expression = Rendering + "DrawingGeometry.Ellipse(new global::MicroSugar.Mxui.Rect(" + Join(cx - rx, cy - ry, rx * 2, ry * 2) + "))";
                }
                break;
            }
            case "RectangleGeometry":
            {
                Allow("Rect", "RadiusX", "RadiusY");
                NoChildren(children, name);
                var radius = Math.Max(Number(attributes.GetValueOrDefault("RadiusX", "0")), Number(attributes.GetValueOrDefault("RadiusY", "0")));
                expression = Rendering + "DrawingGeometry.Rectangle(" + RectLiteral(attributes.GetValueOrDefault("Rect", "0,0,0,0")) +
                    (radius > 0 ? ", new global::MicroSugar.Mxui.CornerRadius(" + Format(radius) + ")" : "") + ")";
                break;
            }
            case "LineGeometry":
            {
                Allow("StartPoint", "EndPoint");
                NoChildren(children, name);
                var (x1, y1) = Point(attributes.GetValueOrDefault("StartPoint", "0,0")); var (x2, y2) = Point(attributes.GetValueOrDefault("EndPoint", "0,0"));
                expression = Parse($"M{Join(x1, y1)} L{Join(x2, y2)}");
                break;
            }
            case "PolylineGeometry":
            {
                Allow("Points", "IsFilled");
                NoChildren(children, name);
                var points = Points(attributes.GetValueOrDefault("Points", ""));
                if (points.Count == 0) { expression = Parse(""); break; }
                var data = new StringBuilder("M" + Join(points[0].X, points[0].Y));
                foreach (var (x, y) in points.Skip(1)) data.Append(" L" + Join(x, y));
                if (Bool(attributes.GetValueOrDefault("IsFilled", "False"))) data.Append(" Z");
                expression = Parse(data.ToString());
                break;
            }
            case "StreamGeometry":
                Allow();
                NoChildren(children, name);
                expression = Parse("");
                break;
            case "PathGeometry":
            {
                Allow("Figures", "FillRule");
                var rule = attributes.TryGetValue("FillRule", out var fill) ? FillRuleFlag(fill) : "F0 ";
                var data = new StringBuilder(rule);
                if (attributes.TryGetValue("Figures", out var figures))
                {
                    if (children.Count != 0) throw new FormatException("PathGeometry takes Figures text or PathFigure objects, not both.");
                    if (figures.TrimStart().StartsWith("F", StringComparison.OrdinalIgnoreCase)) data.Clear(); // the text names its own rule
                    data.Append(figures.Trim());
                }
                foreach (var figure in Unwrap(children, "PathGeometry.Figures")) AppendFigure(data, figure);
                expression = Parse(data.ToString());
                break;
            }
            case "GeometryGroup":
            {
                Allow("FillRule");
                var rule = FillRuleName(attributes.GetValueOrDefault("FillRule"));
                var items = Unwrap(children, "GeometryGroup.Children").Select(child => Compile(child, depth: depth + 1)).ToArray();
                if (items.Length > 256) throw new FormatException("Geometry group budget exceeded.");
                expression = Rendering + "DrawingGeometry.Group(new " + Rendering + "IDrawingGeometry[] { " + string.Join(", ", items) + " }, " + Rendering + "DrawingFillRule." + rule + ")";
                break;
            }
            case "CombinedGeometry":
            {
                Allow("GeometryCombineMode");
                var mode = attributes.GetValueOrDefault("GeometryCombineMode", "Union").Trim() switch
                {
                    "Union" => "Union", "Intersect" => "Intersect", "Xor" => "Xor", "Exclude" => "Difference",
                    var other => throw new FormatException($"Unknown GeometryCombineMode '{other}'."),
                };
                string Operand(string property)
                {
                    var section = children.SingleOrDefault(c => c.Name.LocalName == "CombinedGeometry." + property)
                        ?? throw new FormatException($"CombinedGeometry needs {property}.");
                    var inner = section.Elements().ToArray();
                    if (inner.Length != 1) throw new FormatException($"CombinedGeometry.{property} holds one geometry.");
                    return Compile(inner[0], depth: depth + 1);
                }
                if (children.Any(c => c.Name.LocalName is not ("CombinedGeometry.Geometry1" or "CombinedGeometry.Geometry2")))
                    throw new FormatException("CombinedGeometry takes Geometry1 and Geometry2.");
                expression = "(" + Operand("Geometry1") + ").Combine(" + Operand("Geometry2") + ", " + Rendering + "DrawingPathBooleanOperation." + mode + ")";
                break;
            }
            default: throw new FormatException($"Unknown geometry '{name}'.");
        }
        return transform is null ? expression : "(" + expression + ").Transform(" + transform + ")";
    }

    private static IEnumerable<XElement> Unwrap(List<XElement> children, string section)
    {
        if (children.Count == 1 && children[0].Name.LocalName == section)
        {
            if (children[0].Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new FormatException($"{section} accepts no attributes.");
            return children[0].Elements().ToArray();
        }
        return children;
    }

    private static void NoChildren(List<XElement> children, string name)
    { if (children.Count != 0) throw new FormatException($"{name} has no child objects."); }

    private static void AppendFigure(StringBuilder data, XElement figure)
    {
        if (figure.Name.LocalName != "PathFigure") throw new FormatException("PathGeometry figures are PathFigure objects.");
        var attributes = figure.Attributes().Where(a => !a.IsNamespaceDeclaration).ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.Ordinal);
        foreach (var key in attributes.Keys) if (key is not ("StartPoint" or "IsClosed" or "IsFilled")) throw new FormatException($"Unsupported PathFigure attribute: {key}.");
        var (sx, sy) = Point(attributes.GetValueOrDefault("StartPoint", "0,0"));
        data.Append(data.Length > 0 && data[data.Length - 1] != ' ' ? " " : "").Append("M" + Join(sx, sy));
        foreach (var segment in Unwrap(figure.Elements().ToList(), "PathFigure.Segments"))
        {
            var s = segment.Attributes().Where(a => !a.IsNamespaceDeclaration).ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.Ordinal);
            string P(string key) { var (x, y) = Point(s.TryGetValue(key, out var v) ? v : throw new FormatException($"{segment.Name.LocalName} needs {key}.")); return Join(x, y); }
            switch (segment.Name.LocalName)
            {
                case "LineSegment": data.Append(" L" + P("Point")); break;
                case "BezierSegment": data.Append(" C" + P("Point1") + " " + P("Point2") + " " + P("Point3")); break;
                case "QuadraticBezierSegment": data.Append(" Q" + P("Point1") + " " + P("Point2")); break;
                case "ArcSegment":
                {
                    var (rx, ry) = Point(s.GetValueOrDefault("Size", "0,0"));
                    var rotation = Number(s.GetValueOrDefault("RotationAngle", "0"));
                    var large = Bool(s.GetValueOrDefault("IsLargeArc", "False")) ? 1 : 0;
                    var sweep = s.GetValueOrDefault("SweepDirection", "CounterClockwise").Trim() == "Clockwise" ? 1 : 0;
                    data.Append($" A{Join(rx, ry)} {Format(rotation)} {large},{sweep} {P("Point")}");
                    break;
                }
                case "PolyLineSegment": foreach (var (x, y) in Points(s.GetValueOrDefault("Points", ""))) data.Append(" L" + Join(x, y)); break;
                case "PolyBezierSegment": AppendGroups(data, Points(s.GetValueOrDefault("Points", "")), 3, "C"); break;
                case "PolyQuadraticBezierSegment": AppendGroups(data, Points(s.GetValueOrDefault("Points", "")), 2, "Q"); break;
                default: throw new FormatException($"Unknown path segment '{segment.Name.LocalName}'.");
            }
        }
        if (Bool(attributes.GetValueOrDefault("IsClosed", "False"))) data.Append(" Z");
    }

    private static void AppendGroups(StringBuilder data, List<(double X, double Y)> points, int size, string command)
    {
        if (points.Count % size != 0) throw new FormatException($"{command} segments take points in groups of {size}.");
        for (var i = 0; i < points.Count; i += size)
            data.Append(" " + command + string.Join(" ", points.Skip(i).Take(size).Select(p => Join(p.X, p.Y))));
    }

    internal static string Parse(string data) => Rendering + "DrawingGeometry.Parse(" + DrawingCssCompiler.Quote(data) + ")";
    private static string FillRuleFlag(string value) => FillRuleName(value) == "NonZero" ? "F1 " : "F0 ";
    private static string FillRuleName(string? value) => value?.Trim() switch
    {
        null or "EvenOdd" => "EvenOdd", "NonZero" or "Nonzero" => "NonZero",
        var other => throw new FormatException($"Unknown FillRule '{other}'."),
    };

    private static double Number(string text) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && !double.IsNaN(value) && !double.IsInfinity(value)
            ? value : throw new FormatException($"Invalid number '{text}'.");
    private static bool Bool(string text) => text.Trim() switch
    { "True" or "true" => true, "False" or "false" => false, var other => throw new FormatException($"Invalid boolean '{other}'.") };
    private static string[] Parts(string text) => text.Split(new[] { ',', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
    private static (double X, double Y) Point(string text)
    {
        var parts = Parts(text);
        return parts.Length == 2 ? (Number(parts[0]), Number(parts[1])) : throw new FormatException($"Invalid point '{text}'.");
    }
    private static List<(double X, double Y)> Points(string text)
    {
        var parts = Parts(text);
        if (parts.Length % 2 != 0) throw new FormatException($"Invalid point list '{text}'.");
        var result = new List<(double, double)>();
        for (var i = 0; i < parts.Length; i += 2) result.Add((Number(parts[i]), Number(parts[i + 1])));
        return result;
    }
    private static string RectLiteral(string text)
    {
        var parts = Parts(text);
        if (parts.Length != 4) throw new FormatException($"Invalid rect '{text}'.");
        return "new global::MicroSugar.Mxui.Rect(" + string.Join(", ", parts.Select(p => Format(Number(p)))) + ")";
    }
    private static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string Join(params double[] values) => string.Join(",", values.Select(Format));
}
