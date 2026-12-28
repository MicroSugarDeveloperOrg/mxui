using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Standard TextDecoration objects: a <c>X.TextDecorationStyles</c> section of TextDecoration entries becomes a
/// statically constructed TextDecorationCollection (scalar attributes only; no runtime parsing).</summary>
internal static class DrawingXamlTextDecorationCompiler
{
    private const string Rendering = "global::MicroSugar.Mxui.Rendering.";

    internal static bool TrySection(XElement section, XElement owner, string variable, HashSet<string> seen, List<string> lines)
    {
        if (section.Name != owner.Name.Namespace + (owner.Name.LocalName + ".TextDecorationStyles")) return false;
        try
        {
            if (!seen.Add("TextDecorationStyles") || section.Attributes().Any(a => !a.IsNamespaceDeclaration))
                throw new FormatException("TextDecorationStyles can be declared once, without attributes.");
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
            var items = section.Elements().Select(Compile).ToArray();
            lines.Add($"{variable}.TextDecorationStyles = new {Rendering}TextDecorationCollection {{ {string.Join(", ", items)} }};");
            return true;
        }
        catch (FormatException error) { throw DrawingXamlObjectCompiler.WithLocation(section, error, "XAML", section.Name.LocalName); }
    }

    private static string Compile(XElement entry)
    {
        if (entry.Name.LocalName != "TextDecoration" || entry.HasElements)
            throw new FormatException("TextDecorationStyles accepts TextDecoration entries with attributes.");
        var members = new List<string>();
        foreach (var attribute in entry.Attributes().Where(a => !a.IsNamespaceDeclaration))
        {
            var raw = attribute.Value.Trim();
            var name = attribute.Name.LocalName;
            var value = name switch
            {
                "Location" => Rendering + "TextDecorationKind." + Member(raw, "Underline", "Strikethrough", "Overline", "Baseline"),
                "StrokeThicknessUnit" or "StrokeOffsetUnit" => Rendering + "TextDecorationUnit." + Member(raw, "FontRecommended", "FontRenderingEmSize", "Pixel"),
                "Stroke" => DrawingCssCompiler.CompileCssLiteral(raw, DrawingCssValueKind.Brush),
                "StrokeThickness" or "StrokeOffset" or "StrokeDashOffset" => Number(raw, name),
                "StrokeDashArray" => "new global::MicroSugar.Mxui.DoubleCollection(new double[] { " + string.Join(", ", raw.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(part => Number(part, name))) + " })",
                "StrokeLineCap" => Rendering + "DrawingLineCap." + Member(raw, "Flat", "Round", "Square"),
                _ => throw new FormatException("Unknown TextDecoration property: " + name)
            };
            members.Add(name + " = " + value);
        }
        return $"new {Rendering}TextDecoration {{ {string.Join(", ", members)} }}";
    }

    private static string Member(string raw, params string[] names)
        => names.FirstOrDefault(name => string.Equals(name, raw, StringComparison.OrdinalIgnoreCase))
           ?? throw new FormatException($"'{raw}' must be one of {string.Join(", ", names)}.");

    private static string Number(string raw, string name)
        => double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && !double.IsNaN(value) && !double.IsInfinity(value)
            ? value.ToString("R", CultureInfo.InvariantCulture) + "d"
            : throw new FormatException($"TextDecoration.{name} requires finite numbers.");
}
