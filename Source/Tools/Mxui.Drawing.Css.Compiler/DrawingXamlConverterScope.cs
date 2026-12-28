using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time constructor contracts for public, parameterless IValueConverter resources.</summary>
internal static class DrawingXamlConverterScope
{
    private static readonly AsyncLocal<JsonObject?> Types = new();
    internal static IDisposable Enter(JsonObject? types)
    { var previous = Types.Value; Types.Value = types; return new Lease(() => Types.Value = previous); }

    internal static bool IsResourceType(XName name) => Types.Value?.ContainsKey(name.ToString()) == true;

    internal static bool TryResource(XElement entry, out string value)
    {
        value = "";
        if (Types.Value?[entry.Name.ToString()] is not JsonObject contract) return false;
        if (entry.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)))
            throw new FormatException("A converter resource accepts named property values.");
        var typeName = contract["type"]!.GetValue<string>();
        if (!DrawingCssCompiler.IsValidQualifiedType(typeName)) throw new FormatException("Invalid converter constructor type.");
        var properties = contract["properties"] as JsonObject;
        var assignments = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(XObject location, string name, string text)
        {
            DrawingXamlObjectCompiler.CompileXamlProperty(location, entry.Name.LocalName, name, text, () =>
            {
                if (!DrawingCssCompiler.IsValidIdentifier(name) || properties?[name] is not JsonObject property)
                    throw new FormatException($"Unknown or readonly converter property '{name}'.");
                if (property["converter"]?.GetValue<bool>() == true)
                    throw new FormatException($"Converter property '{name}' requires a nested converter.");
                var kind = (DrawingCssValueKind)property["kind"]!.GetValue<int>();
                var nullable = property["nullable"]!.GetValue<bool>() && DrawingCssCompiler.IsNullableKind(kind);
                var expression = DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(text, kind, out var scalar, nullable)
                    ? scalar : DrawingXamlValueCompiler.CompileLiteral(text, kind, stringAttribute: true);
                if (!assignments.TryAdd(name, expression))
                    throw new FormatException($"Duplicate converter property '{name}'.");
            });
        }

        foreach (var attribute in entry.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration &&
                     attribute.Name != XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml")))
        {
            if (attribute.Name.Namespace != XNamespace.None) throw new FormatException("Converter property attributes must be unqualified.");
            Add(attribute, attribute.Name.LocalName, attribute.Value);
        }
        var prefix = entry.Name.LocalName + ".";
        foreach (var child in entry.Elements())
        {
            if (child.HasElements && child.Name.Namespace == entry.Name.Namespace &&
                child.Name.LocalName.StartsWith(prefix, StringComparison.Ordinal))
            {
                var name = child.Name.LocalName[prefix.Length..];
                var nested = child.Elements().First();
                if (!DrawingCssCompiler.IsValidIdentifier(name) || properties?[name]?["converter"]?.GetValue<bool>() != true ||
                    child.Attributes().Any(a => !a.IsNamespaceDeclaration) || child.Elements().Skip(1).Any() ||
                    child.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)) ||
                    nested.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml")) != null ||
                    !TryResource(nested, out var expression))
                    throw new FormatException($"Property '{name}' requires one unkeyed converter.");
                if (!assignments.TryAdd(name, expression)) throw new FormatException($"Duplicate converter property '{name}'.");
                continue;
            }
            if (child.Name.Namespace != entry.Name.Namespace || !child.Name.LocalName.StartsWith(prefix, StringComparison.Ordinal) ||
                child.HasElements || child.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
                throw new FormatException("A converter property element requires one scalar value.");
            Add(child, child.Name.LocalName[prefix.Length..], child.Value);
        }
        value = $"new {typeName}()" + (assignments.Count == 0 ? "" :
            " { " + string.Join(", ", assignments.Select(member => "@" + member.Key + " = " + member.Value)) + " }");
        return true;
    }
    private sealed class Lease(Action restore) : IDisposable { public void Dispose() => restore(); }
}
