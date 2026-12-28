using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>
/// Standard XAML DrawingBrush and its vector content, compiled to construction code for the runtime Drawing objects
/// (DrawingGroup, GeometryDrawing with DrawingPen). Geometry reuses the geometry compiler (objects or path data),
/// brushes the brush compiler, transforms the transform compiler. ImageDrawing needs a decoded image and is written in
/// code. No reflection: every member is listed here.
/// </summary>
internal static class DrawingXamlDrawingCompiler
{
    private const string Controls = "global::MicroSugar.Mxui.DrawControls.";
    private const string Rendering = "global::MicroSugar.Mxui.Rendering.";

    internal static bool IsDrawingBrush(XName name) => name.LocalName == "DrawingBrush" && Mapped(name);
    internal static bool IsVisualBrush(XName name) => name.LocalName is "DrawingVisualBrush" or "VisualBrush" && Mapped(name);
    internal static bool IsTileBrush(XName name) => IsDrawingBrush(name) || IsVisualBrush(name);

    /// <summary>DrawingVisualBrush: the target is a named element of the page, looked up through the owner's name scope
    /// (the assignment is deferred until the tree is built). Visual accepts {Binding ElementName=X}, {x:Reference X} or #X.</summary>
    internal static string CompileVisualBrush(XElement brush, Dictionary<string, string> attributes, string? ownerVariable)
    {
        if (ownerVariable is null) throw new FormatException("DrawingVisualBrush is supported as a property element on a page (it refers to a named element); in resources, templates or themes create it in code.");
        if (brush.HasElements) throw new FormatException("DrawingVisualBrush has no content; set Visual to a named element.");
        if (!attributes.Remove("Visual", out var visual)) throw new FormatException("DrawingVisualBrush requires Visual=\"{Binding ElementName=Name}\".");
        string? name = null;
        var trimmed = visual.Trim();
        if (trimmed.StartsWith("{Binding", StringComparison.Ordinal) || trimmed.StartsWith("{CompiledBinding", StringComparison.Ordinal))
        {
            // Bindings arrive normalized by discovery (for example "{Binding Path=., ElementName=Target}").
            var binding = DrawingXamlObjectCompiler.ParseBindingExpression(trimmed);
            if (binding.ElementName is { } element && binding.Path is "" or ".") name = element;
        }
        else if (System.Text.RegularExpressions.Regex.Match(trimmed, @"^(?:\{\s*x:Reference\s+(?<name>[A-Za-z_]\w*)\s*\}|#(?<name>[A-Za-z_]\w*))$") is { Success: true } reference)
            name = reference.Groups["name"].Value;
        if (name is null || !System.Text.RegularExpressions.Regex.IsMatch(name, @"^[A-Za-z_]\w*$"))
            throw new FormatException($"DrawingVisualBrush Visual must name an element (ElementName / x:Reference): '{visual}'.");
        // The target's variable is known only once the whole page is compiled: a token, resolved by ResolveElementReferences.
        return TileBrush("DrawingVisualBrush(" + ElementToken + name + "__)", attributes);
    }

    private const string ElementToken = "__MXUI_ELEMENT__";
    private static readonly System.Text.RegularExpressions.Regex ElementTokens = new(ElementToken + @"(?<name>[A-Za-z_]\w*?)__\)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Replaces visual brush target tokens in the deferred lines with the named elements' variables.</summary>
    internal static void ResolveElementReferences(List<string> deferred, List<(string Name, string Variable)> names)
    {
        for (var i = 0; i < deferred.Count; i++)
        {
            if (!deferred[i].Contains(ElementToken, StringComparison.Ordinal)) continue;
            deferred[i] = ElementTokens.Replace(deferred[i], match =>
            {
                var name = match.Groups["name"].Value;
                foreach (var (known, variable) in names) if (known == name) return "(global::MicroSugar.Mxui.DrawControls.DrawingElement)" + variable + ")";
                throw new FormatException($"VisualBrush target '{name}' is not a named element of this page.");
            });
        }
    }
    private static bool Mapped(XName name) => name.NamespaceName == DrawingXamlObjectCompiler.XmlNamespace ||
        DrawingXamlGridCompiler.IsMappedNamespace(name.NamespaceName, "MicroSugar.Mxui.DrawControls");

    internal static string CompileBrush(XElement brush, Dictionary<string, string> attributes)
    {
        var content = Content(brush, "Drawing");
        if (content is null) throw new FormatException("DrawingBrush requires one Drawing (DrawingGroup or GeometryDrawing).");
        return TileBrush("DrawingBrush(" + CompileDrawing(content, 0) + ")", attributes);
    }

    private static string TileBrush(string construction, Dictionary<string, string> attributes)
    {
        var initializers = new List<string>();
        foreach (var (name, value) in attributes)
            initializers.Add(name switch
            {
                "Stretch" => "Stretch = global::MicroSugar.Mxui.Media.ImageStretch." + Enum(value, "None", "Fill", "Uniform", "UniformToFill"),
                "AlignmentX" => "AlignmentX = global::MicroSugar.Mxui.HorizontalAlignment." + Enum(value, "Left", "Center", "Right"),
                "AlignmentY" => "AlignmentY = global::MicroSugar.Mxui.VerticalAlignment." + Enum(value, "Top", "Center", "Bottom"),
                "TileMode" => "TileMode = " + Controls + "DrawingTileMode." + Enum(value, "None", "Tile", "FlipX", "FlipY", "FlipXY"),
                "SourceRect" => "SourceRect = " + RelativeRect(value),
                "DestinationRect" => "DestinationRect = " + RelativeRect(value),
                _ => throw new FormatException($"Unsupported tile brush property: '{name}'."),
            });
        var code = "new " + Controls + construction;
        return initializers.Count == 0 ? code : code + " { " + string.Join(", ", initializers) + " }";
    }

    internal static string CompileDrawing(XElement element, int depth)
    {
        if (depth > 32 || !Mapped(element.Name)) throw new FormatException($"Unsupported Drawing object: '{element.Name.LocalName}'.");
        var attributes = Attributes(element);
        switch (element.Name.LocalName)
        {
            case "GeometryDrawing":
            {
                Allow(element, attributes, "Geometry", "Brush");
                var geometry = attributes.TryGetValue("Geometry", out var data) ? PathData(data)
                    : Section(element, "Geometry") is { } geometryObject ? "(" + DrawingXamlGeometryCompiler.Compile(geometryObject) + ")"
                    : throw new FormatException("GeometryDrawing requires a Geometry.");
                var brush = attributes.TryGetValue("Brush", out var brushValue) ? BrushValue(brushValue)
                    : Section(element, "Brush") is { } brushObject ? DrawingXamlBrushCompiler.Compile(brushObject, allowKey: false) : "null";
                var pen = Section(element, "Pen") is { } penObject ? Pen(penObject) : "null";
                return "new " + Controls + "GeometryDrawing(" + geometry + ", " + brush + ", " + pen + ")";
            }
            case "DrawingGroup":
            {
                Allow(element, attributes, "Opacity", "Transform", "ClipGeometry");
                var children = element.Elements().Where(child => !child.Name.LocalName.StartsWith("DrawingGroup.", StringComparison.Ordinal)).ToList();
                if (element.Element(element.Name.Namespace + "DrawingGroup.Children") is { } container) children.AddRange(container.Elements());
                var initializers = new List<string>();
                if (attributes.TryGetValue("Opacity", out var opacity)) initializers.Add("Opacity = " + DrawingXamlValueCompiler.CompileLiteral(opacity, DrawingCssValueKind.Double, true));
                if (attributes.TryGetValue("Transform", out var transform)) initializers.Add("Transform = " + DrawingXamlValueCompiler.CompileLiteral(transform, DrawingCssValueKind.Transform, true));
                else if (Section(element, "Transform") is { } transformObject) initializers.Add("Transform = (" + DrawingXamlTransformCompiler.Compile(transformObject) + ").Value");
                if (attributes.TryGetValue("ClipGeometry", out var clip)) initializers.Add("ClipGeometry = " + PathData(clip));
                else if (Section(element, "ClipGeometry") is { } clipObject) initializers.Add("ClipGeometry = " + Rendering + "DrawingGeometry.Freeze(" + DrawingXamlGeometryCompiler.Compile(clipObject) + ")");
                var code = "new " + Controls + "DrawingGroup(" + string.Join(", ", children.Select(child => CompileDrawing(child, depth + 1))) + ")";
                return initializers.Count == 0 ? code : code + " { " + string.Join(", ", initializers) + " }";
            }
            case "ImageDrawing":
                throw new FormatException("ImageDrawing needs a decoded image: create it in code (new ImageDrawing(image, rect)).");
            default:
                throw new FormatException($"Unsupported Drawing object: '{element.Name.LocalName}'.");
        }
    }

    private static string Pen(XElement pen)
    {
        if (pen.Name.LocalName is not ("Pen" or "DrawingPen")) throw new FormatException("GeometryDrawing.Pen holds one Pen.");
        var attributes = Attributes(pen);
        Allow(pen, attributes, "Brush", "Thickness", "LineCap", "LineJoin", "MiterLimit");
        var brush = attributes.TryGetValue("Brush", out var value) ? BrushValue(value)
            : Section(pen, "Brush") is { } brushObject ? DrawingXamlBrushCompiler.Compile(brushObject, allowKey: false)
            : throw new FormatException("Pen requires a Brush.");
        string Number(string name, string fallback) => attributes.TryGetValue(name, out var number) ? DrawingXamlValueCompiler.CompileLiteral(number, DrawingCssValueKind.Double, true) : fallback;
        var cap = attributes.TryGetValue("LineCap", out var capValue) ? Rendering + "DrawingLineCap." + Enum(capValue, "Flat", "Round", "Square") : Rendering + "DrawingLineCap.Flat";
        var join = attributes.TryGetValue("LineJoin", out var joinValue) ? Rendering + "DrawingLineJoin." + Enum(joinValue, "Miter", "Bevel", "Round") : Rendering + "DrawingLineJoin.Miter";
        return "new " + Controls + "DrawingPen(" + brush + ", " + Number("Thickness", "1d") + ", " + cap + ", " + join + ", " + Number("MiterLimit", "10d") + ")";
    }

    private static string PathData(string value) => DrawingXamlGeometryCompiler.Parse(value);
    private static string BrushValue(string value) => DrawingXamlValueCompiler.CompileLiteral(value, DrawingCssValueKind.Brush, true);

    private static string RelativeRect(string value)
    {
        var parts = value.Split(',');
        if (parts.Length != 4) throw new FormatException("A relative rectangle is X,Y,Width,Height (all in % for relative units).");
        var relative = parts.All(part => part.Trim().EndsWith("%", StringComparison.Ordinal));
        if (!relative && parts.Any(part => part.Trim().EndsWith("%", StringComparison.Ordinal))) throw new FormatException("Mixing % and pixels in a relative rectangle is not supported.");
        string Number(string part)
        {
            var text = part.Trim().TrimEnd('%');
            if (!double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number))
                throw new FormatException($"Invalid relative rectangle value: '{part}'.");
            return (relative ? number / 100 : number).ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "d";
        }
        return "new " + Rendering + "RelativeRect(" + string.Join(", ", parts.Select(Number)) + ", " + Rendering + "RelativeUnit." + (relative ? "Relative" : "Absolute") + ")";
    }

    private static string Enum(string value, params string[] members)
    {
        var match = members.FirstOrDefault(member => string.Equals(member, value.Trim(), StringComparison.OrdinalIgnoreCase));
        return match ?? throw new FormatException($"Invalid value '{value}': expected {string.Join(", ", members)}.");
    }

    private static Dictionary<string, string> Attributes(XElement element)
    {
        if (element.Attributes().Any(a => !a.IsNamespaceDeclaration && a.Name.Namespace != XNamespace.None)) throw new FormatException($"{element.Name.LocalName} attributes have no namespace.");
        return element.Attributes().Where(a => !a.IsNamespaceDeclaration).ToDictionary(a => a.Name.LocalName, a => a.Value.Trim(), StringComparer.Ordinal);
    }
    private static void Allow(XElement element, Dictionary<string, string> attributes, params string[] names)
    {
        foreach (var key in attributes.Keys) if (!names.Contains(key)) throw new FormatException($"Unsupported {element.Name.LocalName} property: '{key}'.");
    }
    /// <summary>The single object inside &lt;Owner.Name&gt;.</summary>
    private static XElement? Section(XElement owner, string name)
    {
        if (owner.Element(owner.Name.Namespace + (owner.Name.LocalName + "." + name)) is not { } section) return null;
        var inner = section.Elements().ToArray();
        if (inner.Length != 1) throw new FormatException($"{owner.Name.LocalName}.{name} holds exactly one object.");
        return inner[0];
    }
    /// <summary>The content object: &lt;Owner.Name&gt; or the single direct child.</summary>
    private static XElement? Content(XElement owner, string name)
    {
        if (Section(owner, name) is { } section) return section;
        var direct = owner.Elements().Where(child => !child.Name.LocalName.StartsWith(owner.Name.LocalName + ".", StringComparison.Ordinal)).ToArray();
        return direct.Length switch { 0 => null, 1 => direct[0], _ => throw new FormatException($"{owner.Name.LocalName} holds one {name}.") };
    }
}
