using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>One build-time typed-value contract for styles, trees, templates and native properties.</summary>
internal static class DrawingXamlValueCompiler
{
    // XAML follows Core Color.FromHex (ARGB). CSS keeps its own standard RGBA
    // grammar; normalize only at the XAML boundary before sharing the typed IR.
    internal static string CssColorValue(string value, DrawingCssValueKind kind)
    {
        if (kind is not (DrawingCssValueKind.Color or DrawingCssValueKind.Brush)) return value;
        var text = value.Trim();
        // Preserve the framework's historical XAML palette; CSS darkgray is #a9a9a9.
        if (text.Equals("DarkGray", StringComparison.OrdinalIgnoreCase)) return "#404040";
        if (!text.StartsWith('#')) return value;
        return text.Length switch
        {
            5 => "#" + text[2..] + text[1],
            9 => "#" + text[3..] + text[1..3],
            _ => value
        };
    }
    internal static string CompileLiteral(string value, DrawingCssValueKind kind, bool stringAttribute) =>
        DrawingCssCompiler.CompileLiteral(CssColorValue(value, kind), kind, stringAttribute);
    internal static string CompileColor(string value, bool allowResource) =>
        DrawingCssValueCompiler.CompileColor(CssColorValue(value, DrawingCssValueKind.Color), allowResource);
    internal static string? CompileSetter(string name, string value, IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties, bool stringAttribute) =>
        DrawingCssCompiler.CompileSetter(name, properties.TryGetValue(name, out var property) ? CssColorValue(value, property.ValueKind) : value, properties, stringAttribute);
    internal static string CompileLocalAssignment(string variable, DrawingCssPropertySymbol property, string value) =>
        DrawingCssCompiler.CompileLocalAssignment(variable, property, CssColorValue(value, property.ValueKind));

    internal static bool TryPropertyValue(XElement section, DrawingCssValueKind kind, bool nullable, out string expression)
    {
        expression = "";
        if (!section.HasElements) return false; // Existing scalar text/resource/binding paths retain their semantics.
        expression = Compile(section, kind, nullable);
        return true;
    }

    internal static string Compile(XElement section, DrawingCssValueKind expected, bool nullable)
    {
        if (DrawingClrValueScope.IsCustom(expected) &&
            DrawingClrValueScope.TryPropertyValue(section, expected, nullable, out var custom)) return custom;
        if (section.Attributes().Any(a => !a.IsNamespaceDeclaration))
            throw new FormatException("A typed value property cannot have attributes.");
        DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
        var children = section.Elements().Take(2).ToArray();
        if (children.Length != 1) throw new FormatException("A value property requires exactly one typed value object.");
        return Element(children[0], expected, nullable);
    }

    internal static string Element(XElement value, DrawingCssValueKind expected, bool nullable = false,
        bool allowKey = false, bool allowStatic = true)
    {
        if (DrawingXamlCacheModeCompiler.IsBitmapCache(value.Name))
        {
            if (expected is not (DrawingCssValueKind.CacheMode or DrawingCssValueKind.Object))
                throw new FormatException("BitmapCache requires a CacheMode or Object property.");
            return DrawingXamlCacheModeCompiler.Compile(value, allowKey);
        }
        if (DrawingXamlGeometryCompiler.IsGeometry(value.Name))
        {
            if (!DrawingXamlGeometryCompiler.TryKind(out var geometry) || expected != geometry && expected != DrawingCssValueKind.Object)
                throw new FormatException("A geometry object requires a geometry property.");
            return DrawingXamlGeometryCompiler.Compile(value, allowKey);
        }
        if (DrawingClrValueScope.IsCustom(expected)) return DrawingClrValueScope.Element(value, allowKey);
        if (DrawingXamlTransformCompiler.IsTransform(value.Name))
        {
            var expression = DrawingXamlTransformCompiler.Compile(value, allowKey);
            return expected switch
            {
                DrawingCssValueKind.Transform => "(" + expression + ").Value",
                DrawingCssValueKind.TransformSource or DrawingCssValueKind.Object => expression,
                _ => throw new FormatException("Transform object requires a transform property.")
            };
        }
        if (expected == DrawingCssValueKind.Transitions && DrawingXamlTransitionCompiler.IsCollection(value.Name))
            return DrawingXamlTransitionCompiler.Compile(value, allowKey);
        if (value.Name == XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Null")
        {
            if (value.HasElements || value.Attributes().Any(a => !a.IsNamespaceDeclaration))
                throw new FormatException("x:Null cannot have attributes or children.");
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(value);
            DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension("{x:Null}", expected, out var nil, nullable);
            return nil;
        }
        if (DrawingXamlBrushCompiler.IsBrushElement(value))
        {
            if (expected is not (DrawingCssValueKind.Brush or DrawingCssValueKind.Object)) throw new FormatException("A Brush object requires a Brush or Object property.");
            return DrawingXamlBrushCompiler.Compile(value, allowKey);
        }
        if (value.Name.LocalName == "Template" && !DrawingXamlObjectCompiler.TryResourceKind(value.Name, out _))
            throw new FormatException("<Template> (per-target content) is supported only as a Setter value.");
        if (!DrawingXamlObjectCompiler.TryResourceKind(value.Name, out var actual) ||
            (expected != DrawingCssValueKind.Object && !DrawingCssCompiler.EquivalentKind(actual, expected)))
            throw new FormatException("Typed value object does not match its property type.");
        // An object slot can box a statically known value; it is not a request for runtime CLR parsing.
        if (expected == DrawingCssValueKind.Object) expected = actual;
        if (TryComponents(value, expected, allowKey, out var components)) return components;
        if (value.Attributes().Any(a => !a.IsNamespaceDeclaration && !(allowKey && a.Name == XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Key")))
            throw new FormatException("An inline typed value cannot have attributes or resource keys.");
        if (DrawingXamlGridCompiler.TryCollectionResource(value, out _, out var collection)) return collection;
        if (value.HasElements) throw new FormatException("This typed value requires scalar text, not CLR property children.");
        var raw = actual == DrawingCssValueKind.String ? value.Value : value.Value.Trim();
        if (raw.Trim() == "{x:Null}")
            throw new FormatException("A typed value cannot contain x:Null text; use an x:Null object in a nullable slot.");
        if (!allowStatic && raw.TrimStart().StartsWith('{') && !raw.StartsWith("{}", StringComparison.Ordinal))
            throw new FormatException("Constructor arguments do not support binding/resource/static markup expressions.");
        if (DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(raw, expected, out var literal, nullable)) return literal;
        if (raw.TrimStart().StartsWith('{'))
            throw new FormatException("Nested binding/resource expressions are not supported; use the property/Setter Value attribute or escape literal strings with {}.");
        // Use the target kind, so x:Double on Opacity retains its [0,1] validation.
        return CompileLiteral(raw, expected, stringAttribute: true);
    }

    private static bool TryComponents(XElement value, DrawingCssValueKind kind, bool allowKey, out string expression)
    {
        expression = "";
        if (kind is not (DrawingCssValueKind.Thickness or DrawingCssValueKind.CornerRadius or DrawingCssValueKind.GridLength)) return false;
        var attributes = value.Attributes().Where(a => !a.IsNamespaceDeclaration &&
            !(allowKey && a.Name == XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Key")).ToArray();
        if (attributes.Length == 0 && !value.HasElements) return false;
        DrawingXamlStyleCompiler.RequireWhitespaceOnly(value);
        var names = kind switch
        {
            DrawingCssValueKind.Thickness => new[] { "Left", "Top", "Right", "Bottom" },
            DrawingCssValueKind.CornerRadius => new[] { "TopLeft", "TopRight", "BottomRight", "BottomLeft" },
            _ => new[] { "Value", "GridUnitType" }
        };
        var members = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string name, string raw)
        {
            if (!names.Contains(name, StringComparer.Ordinal)) throw new FormatException($"Unknown {kind} component '{name}'.");
            if (!members.TryAdd(name, raw.Trim())) throw new FormatException($"Duplicate {kind} component '{name}'.");
        }
        foreach (var attribute in attributes)
        {
            if (attribute.Name.Namespace != XNamespace.None) throw new FormatException("Component attributes must be unqualified.");
            Add(attribute.Name.LocalName, attribute.Value);
        }
        foreach (var section in value.Elements())
        {
            var prefix = value.Name.LocalName + ".";
            if (section.Name.Namespace != value.Name.Namespace || !section.Name.LocalName.StartsWith(prefix, StringComparison.Ordinal) ||
                section.Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new FormatException("Component children must be property elements of their value type.");
            var name = section.Name.LocalName[prefix.Length..];
            if (!section.HasElements) Add(name, section.Value);
            else
            {
                DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
                var children = section.Elements().Take(2).ToArray();
                if (name == "GridUnitType" || children.Length != 1 || children[0].Name != XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Double" ||
                    children[0].HasElements || children[0].Attributes().Any(a => !a.IsNamespaceDeclaration))
                    throw new FormatException("Numeric components require exactly one x:Double leaf.");
                Add(name, children[0].Value);
            }
        }
        string Number(string name, string fallback = "0") => CompileLiteral(members.GetValueOrDefault(name, fallback), DrawingCssValueKind.Double, true);
        if (kind != DrawingCssValueKind.GridLength)
        {
            expression = $"new global::MicroSugar.Mxui.{kind}({string.Join(", ", names.Select(name => Number(name)))})";
            return true;
        }
        var unit = members.GetValueOrDefault("GridUnitType", "Pixel");
        if (unit is not ("Auto" or "Pixel" or "Star")) throw new FormatException("GridUnitType requires Auto, Pixel or Star.");
        var rawValue = members.GetValueOrDefault("Value", unit == "Star" ? "1" : "0");
        Number("Value", unit == "Star" ? "1" : "0");
        if (unit == "Auto" && double.Parse(rawValue, System.Globalization.CultureInfo.InvariantCulture) != 0)
            throw new FormatException("Auto GridLength requires a zero Value.");
        expression = DrawingXamlGridCompiler.CompileLength(unit == "Auto" ? "Auto" : rawValue + (unit == "Star" ? "*" : ""));
        return true;
    }

    internal static void CheckDuplicate(string name, string field, IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        HashSet<string> seen, string? owner = null)
    {
        if (seen.Contains(name)) return; // Keep the existing exact-name diagnostic on each frontend.
        if (seen.Any(alias => properties.TryGetValue(alias, out var previous) &&
            (owner is null ? previous : previous.ForOwner(owner)).FieldName == field))
            throw new FormatException("Duplicate property declaration (including aliases): '" + name + "'.");
    }

    internal static bool TryDrawingProperty(XElement section, XElement owner, DrawingXamlObjectSymbol symbol,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties, HashSet<string> seen,
        out DrawingCssPropertySymbol property, out string expression)
    {
        property = null!; expression = "";
        var prefix = owner.Name.LocalName + ".";
        if (section.Name.Namespace != owner.Name.Namespace || !section.Name.LocalName.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var name = section.Name.LocalName[prefix.Length..];
        if (!symbol.Properties.Contains(name) || !properties.TryGetValue(name, out property!)) return false;
        property = property.ForOwner(symbol.TypeName);
        using var transitionScope = DrawingXamlTransitionCompiler.Enter(DrawingCompilerProperties.ForOwner(properties, symbol.TypeName));
        if (!TryPropertyValue(section, property.ValueKind, property.IsNullable, out expression)) return false;
        var field = property.FieldName;
        if (symbol.Properties.Any(alias => seen.Contains(alias) && properties.TryGetValue(alias, out var other) &&
            other.ForOwner(symbol.TypeName).FieldName == field))
            throw new FormatException($"Duplicate XAML property '{name}'.");
        seen.Add(name);
        if (!DrawingCssCompiler.IsValidQualifiedType(property.FieldName)) throw new FormatException("Invalid value property field.");
        return true;
    }
}
